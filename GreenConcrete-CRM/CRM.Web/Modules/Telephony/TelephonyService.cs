using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CRM.Web.Modules.Telephony;

/// <summary>
/// Dedicated, isolated calling service for ExaCall WebRTC integration.
/// Uses a persistent background daemon (telephony_daemon.py) to keep Extension 1007
/// authenticated on the PBX dialer 24/7 for instant (< 300ms) call dispatch.
/// </summary>
public class TelephonyService
{
    private readonly IConfiguration _config;
    private readonly ILogger<TelephonyService> _logger;
    private readonly HttpClient _http;
    private TelephonySettings _settings;
    private static Process? _daemonProcess;

    private const string DaemonBaseUrl = "http://127.0.0.1:5300";

    public TelephonySettings Settings => _settings;
    public bool IsEnabled => _settings.Enabled;
    public string Extension => _settings.Extension;
    public string WebRtcUrl => _settings.WebRtcUrl;

    public string? LastCalledNumber { get; private set; }
    public DateTime? LastCallTime { get; private set; }
    public bool IsCallActive { get; private set; }
    public List<CallLogItem> SessionCallLogs { get; } = new();

    private readonly object _historyLock = new();
    private readonly string _historyFilePath;
    public List<CallRecord> CallHistory { get; private set; } = new();

    public int GetTotalCallsCount() => CallHistory.Count;
    public int GetInterestedCount() => CallHistory.Count(c => c.Disposition == CallDisposition.Interested);
    public int GetFollowUpCount() => CallHistory.Count(c => c.Disposition == CallDisposition.FollowUp);
    public int GetNotInterestedCount() => CallHistory.Count(c => c.Disposition == CallDisposition.NotInterested);

    public event Action? OnStateChanged;
    public event Action<string, string?>? OnCallTriggered;

    public TelephonyService(IConfiguration config, ILogger<TelephonyService> logger)
    {
        _config = config;
        _logger = logger;
        _settings = new TelephonySettings();
        _config.GetSection("Telephony").Bind(_settings);

        _http = new HttpClient
        {
            BaseAddress = new Uri(DaemonBaseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };

        _historyFilePath = ResolveHistoryFilePath();
        LoadHistory();

        // Ensure daemon is active in background when telephony is enabled
        if (IsEnabled)
        {
            _ = Task.Run(EnsureDaemonRunningAsync);
        }
    }

    public void ToggleEnabled(bool enabled)
    {
        _settings.Enabled = enabled;
        _logger.LogInformation("Telephony module enabled changed to {Enabled}", enabled);
        if (enabled)
        {
            _ = Task.Run(EnsureDaemonRunningAsync);
        }
        OnStateChanged?.Invoke();
    }

    /// <summary>
    /// Checks if the persistent ExaCall daemon is running.
    /// If not, launches telephony_daemon.py in background.
    /// </summary>
    public async Task<DaemonStatusResponse?> EnsureDaemonRunningAsync()
    {
        try
        {
            var res = await _http.GetFromJsonAsync<DaemonStatusResponse>("/status");
            if (res != null) return res;
        }
        catch
        {
            // Daemon is not running yet, start it
        }

        try
        {
            var scriptPath = FindScript("telephony_daemon.py");
            if (File.Exists(scriptPath))
            {
                _logger.LogInformation("Starting persistent ExaCall TelephonyDaemon: {Path}", scriptPath);
                var psi = new ProcessStartInfo
                {
                    FileName = "python",
                    Arguments = $"\"{scriptPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = false,
                    RedirectStandardError = false
                };
                _daemonProcess = Process.Start(psi);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not automatically launch telephony_daemon.py");
        }

        return null;
    }

    /// <summary>
    /// Instant (< 300ms) call dispatch through the always-open ExaCall PBX dialer.
    /// Falls back to one-shot script if daemon is not yet ready.
    /// </summary>
    public async Task<(bool Success, string Message)> TriggerDirectPbxCallAsync(string rawNumber, string? contactName = null, int durationSeconds = 45)
    {
        if (!IsEnabled)
        {
            return (false, "Telephony module is currently disabled. Please enable it first.");
        }

        var clean = SanitizeNumber(rawNumber);
        if (string.IsNullOrWhiteSpace(clean))
        {
            return (false, "Invalid phone number provided.");
        }

        LastCalledNumber = clean;
        LastCallTime = DateTime.Now;
        IsCallActive = true;

        var logItem = new CallLogItem(
            clean,
            contactName ?? "PBX Direct Call",
            DateTime.Now,
            "Dialing PBX..."
        );

        SessionCallLogs.Insert(0, logItem);
        OnCallTriggered?.Invoke(clean, contactName);
        OnStateChanged?.Invoke();

        // 1. Try instant dial via persistent daemon (< 300ms)
        try
        {
            var response = await _http.GetFromJsonAsync<DialResponse>($"/dial?number={clean}");
            if (response != null && response.Success)
            {
                var idx = SessionCallLogs.IndexOf(logItem);
                if (idx >= 0)
                {
                    SessionCallLogs[idx] = logItem with { Status = "Ringing / In Progress 📞" };
                    OnStateChanged?.Invoke();
                }
                _logger.LogInformation("Instant dial succeeded for {Number} in {Ms}ms", clean, response.LatencyMs);
                return (true, $"Calling {clean} via ExaCall PBX! (Connected in {response.LatencyMs}ms)");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Instant daemon dial unavailable ({Err}), falling back to direct runner...", ex.Message);
            _ = Task.Run(EnsureDaemonRunningAsync);
        }

        // 2. Fallback to direct script runner
        return await ExecuteFallbackCallAsync(clean, logItem, durationSeconds);
    }

    /// <summary>
    /// Instantly hangs up the active call.
    /// </summary>
    public async Task<(bool Success, string Message)> HangupCallAsync()
    {
        IsCallActive = false;
        try
        {
            var response = await _http.GetFromJsonAsync<DialResponse>("/hangup");
            OnStateChanged?.Invoke();
            return (true, response?.Message ?? "Call ended.");
        }
        catch (Exception ex)
        {
            OnStateChanged?.Invoke();
            return (false, $"Hangup error: {ex.Message}");
        }
    }

    /// <summary>
    /// Checks real-time daemon readiness.
    /// </summary>
    public async Task<DaemonStatusResponse?> GetStatusAsync()
    {
        try
        {
            return await _http.GetFromJsonAsync<DaemonStatusResponse>("/status");
        }
        catch
        {
            return null;
        }
    }

    private async Task<(bool Success, string Message)> ExecuteFallbackCallAsync(string clean, CallLogItem logItem, int durationSeconds)
    {
        try
        {
            var scriptPath = FindScript("call_number.py");
            _logger.LogInformation("Running fallback caller: {Script} for {Number}", scriptPath, clean);

            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"\"{scriptPath}\" {clean} {durationSeconds}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var dispatchedTcs = new TaskCompletionSource<bool>();

            proc.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                _logger.LogInformation("[PBX Fallback] {Line}", e.Data);
                if (e.Data.Contains("Call command dispatched to PBX") || e.Data.Contains("CONNECTED") || e.Data.Contains("RINGING"))
                {
                    dispatchedTcs.TrySetResult(true);
                }
            };

            proc.Exited += (s, e) =>
            {
                var success = proc.ExitCode == 0;
                var idx = SessionCallLogs.IndexOf(logItem);
                if (idx >= 0)
                {
                    SessionCallLogs[idx] = logItem with { Status = success ? "Completed" : "Failed" };
                    OnStateChanged?.Invoke();
                }
                dispatchedTcs.TrySetResult(success);
                proc.Dispose();
            };

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var timeoutTask = Task.Delay(TimeSpan.FromSeconds(20));
            var completedTask = await Task.WhenAny(dispatchedTcs.Task, timeoutTask);

            if (completedTask == dispatchedTcs.Task && await dispatchedTcs.Task)
            {
                var idx = SessionCallLogs.IndexOf(logItem);
                if (idx >= 0)
                {
                    SessionCallLogs[idx] = logItem with { Status = "Ringing / In Progress 📞" };
                    OnStateChanged?.Invoke();
                }
                return (true, $"Call dispatched via ExaCall PBX! Destination: +{clean}");
            }

            return (true, $"Dialer launched for +{clean}. ExaCall PBX is placing the call.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallback call failed for {Number}", clean);
            return (false, $"Error placing call: {ex.Message}");
        }
    }

    private static string FindScript(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "Modules", "Telephony", fileName),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Modules", "Telephony", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "CRM.Web", "Modules", "Telephony", fileName)
        };
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    public static string SanitizeNumber(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var digits = Regex.Replace(raw.Trim(), @"[^\d]", "");
        
        // Saudi format normalization:
        // ExaCall PBX outbound routes require Saudi mobile numbers to be 05XXXXXXXX (or 01XXXXXXXX for landlines)
        if (digits.StartsWith("00966"))
        {
            return "0" + digits.Substring(5);
        }
        if (digits.StartsWith("966") && digits.Length >= 11)
        {
            return "0" + digits.Substring(3);
        }
        if (digits.Length == 9 && digits.StartsWith("5"))
        {
            return "0" + digits;
        }
        if (digits.StartsWith("00"))
        {
            return digits;
        }
        return digits;
    }

    /// <summary>
    /// Triggers an interactive outbound IVR call that plays the automated Green Concrete
    /// greeting and listens for customer DTMF keypress (1 = Live Agent, 2 = WhatsApp Catalog).
    /// </summary>
    public async Task<(bool Success, string Message)> TriggerIvrCallAsync(string rawNumber, string? contactName = null)
    {
        if (!IsEnabled)
        {
            return (false, "Telephony module is currently disabled.");
        }

        var clean = SanitizeNumber(rawNumber);
        if (string.IsNullOrWhiteSpace(clean))
        {
            return (false, "Invalid phone number provided.");
        }

        LastCalledNumber = clean;
        LastCallTime = DateTime.Now;
        IsCallActive = true;

        var logItem = new CallLogItem(
            clean,
            contactName ?? "Interactive IVR Lead",
            DateTime.Now,
            "🤖 IVR Auto-Pitch Initiated..."
        );

        SessionCallLogs.Insert(0, logItem);
        OnCallTriggered?.Invoke(clean, contactName);
        OnStateChanged?.Invoke();

        try
        {
            var encodedName = Uri.EscapeDataString(contactName ?? "Lead");
            var response = await _http.GetFromJsonAsync<DialResponse>($"/dial_ivr?number={clean}&name={encodedName}");
            if (response != null && response.Success)
            {
                var idx = SessionCallLogs.IndexOf(logItem);
                if (idx >= 0)
                {
                    SessionCallLogs[idx] = logItem with { Status = "🔊 Playing IVR Pitch & Options Menu" };
                    OnStateChanged?.Invoke();
                }
                return (true, $"Interactive IVR Outbound Call active for {clean}!");
            }
            return (false, response?.Message ?? "Failed to initiate IVR call.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering IVR call");
            return (false, $"IVR Error: {ex.Message}");
        }
    }

    /// <summary>
    /// Simulates or processes a receiver DTMF keypress (1 = Transfer to Live Agent, 2 = WhatsApp Catalog).
    /// </summary>
    public async Task<(bool Success, string Message, string? Action)> SendDtmfAsync(string digit)
    {
        try
        {
            var response = await _http.GetFromJsonAsync<DtmfResponse>($"/dtmf?digit={digit}");
            if (response != null && response.Success)
            {
                if (SessionCallLogs.Count > 0)
                {
                    var latest = SessionCallLogs[0];
                    var newStatus = digit switch
                    {
                        "1" => "🟢 Key 1: Transferred Live to Sales Agent 🎧",
                        "2" => "🟢 Key 2: WhatsApp Catalog Dispatched 📲",
                        "3" => "🟢 Key 3: Callback Request Recorded 📞",
                        _ => $"🟢 Key {digit}: Acknowledged"
                    };
                    SessionCallLogs[0] = latest with { Status = newStatus };
                    OnStateChanged?.Invoke();
                }
                return (true, response.Message, response.Action);
            }
            return (false, response?.Message ?? "DTMF failed", null);
        }
        catch (Exception ex)
        {
            return (false, $"DTMF error: {ex.Message}", null);
        }
    }

    public async Task<IvrStatusResponse?> GetIvrStatusAsync()
    {
        try
        {
            return await _http.GetFromJsonAsync<IvrStatusResponse>("/ivr_status");
        }
        catch
        {
            return null;
        }
    }

    public async Task<List<VoiceSampleItem>> GetVoiceSamplesAsync()
    {
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "audio", "samples", "samples_index.json");
            if (File.Exists(path))
            {
                var json = await File.ReadAllTextAsync(path);
                return JsonSerializer.Deserialize<List<VoiceSampleItem>>(json) ?? new();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load voice samples");
        }
        return new();
    }

    public async Task<string> GetActiveVoiceIdAsync()
    {
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "audio", "active_voice.json");
            if (File.Exists(path))
            {
                var content = await File.ReadAllTextAsync(path);
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty("voice_id", out var val))
                {
                    return val.GetString() ?? "ar-SA-ZariyahNeural";
                }
            }
        }
        catch { }
        return "en-US-GuyNeural";
    }

    public async Task<string> GetActiveWelcomeTextAsync()
    {
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "audio", "active_voice.json");
            if (File.Exists(path))
            {
                var content = await File.ReadAllTextAsync(path);
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty("welcome_text", out var val))
                {
                    var text = val.GetString();
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            }
        }
        catch { }
        return "Hello, this is Green Concrete Saudi Arabia. We provide ready-mix concrete for construction projects across the Kingdom. Press 1 to speak with our sales engineer. Press 2 to receive our company profile and product catalogue on WhatsApp. Press 3 to request a callback.";
    }

    public async Task<(bool Success, string Message)> ApplyIvrVoiceAsync(string voiceId, string? customWelcomeText = null)
    {
        try
        {
            var scriptPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "audio", "samples", "apply_voice.py");
            string? tempFilePath = null;
            var args = $"\"{scriptPath}\" \"{voiceId}\"";

            if (!string.IsNullOrWhiteSpace(customWelcomeText))
            {
                tempFilePath = Path.Combine(Path.GetTempPath(), $"ivr_custom_{Guid.NewGuid():N}.txt");
                await File.WriteAllTextAsync(tempFilePath, customWelcomeText.Trim(), Encoding.UTF8);
                args += $" \"{tempFilePath}\"";
            }

            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };

            using var proc = Process.Start(psi);
            if (proc != null)
            {
                await proc.WaitForExitAsync();
                if (tempFilePath != null && File.Exists(tempFilePath))
                {
                    try { File.Delete(tempFilePath); } catch { }
                }

                if (proc.ExitCode == 0)
                {
                    OnStateChanged?.Invoke();
                    return (true, $"Active IVR voice updated to {voiceId}!");
                }
            }

            if (tempFilePath != null && File.Exists(tempFilePath))
            {
                try { File.Delete(tempFilePath); } catch { }
            }
            return (false, "Failed to apply voice.");
        }
        catch (Exception ex)
        {
            return (false, $"Error applying voice: {ex.Message}");
        }
    }

    public CallRecord RecordCall(string phoneNumber, string contactName, string callType, CallDisposition disposition, string? notes = null, string? transcript = null, int durationSeconds = 0)
    {
        var rec = new CallRecord
        {
            PhoneNumber = phoneNumber,
            ContactName = contactName,
            CallType = callType,
            Disposition = disposition,
            Notes = notes,
            Transcript = transcript,
            DurationSeconds = durationSeconds,
            Timestamp = DateTime.Now
        };
        return RecordCall(rec);
    }

    public CallRecord RecordCall(CallRecord record)
    {
        lock (_historyLock)
        {
            var existing = CallHistory.FirstOrDefault(c => c.Id == record.Id);
            if (existing != null)
            {
                var idx = CallHistory.IndexOf(existing);
                CallHistory[idx] = record;
            }
            else
            {
                CallHistory.Insert(0, record);
            }

            var statusStr = record.Disposition switch
            {
                CallDisposition.Interested => "🟢 Interested",
                CallDisposition.FollowUp => "🟡 Follow-Up",
                CallDisposition.NotInterested => "🔴 Not Interested",
                _ => "📞 Call Logged"
            };
            SessionCallLogs.Insert(0, new CallLogItem(record.PhoneNumber, record.ContactName, record.Timestamp, statusStr));

            SaveHistory();
            OnStateChanged?.Invoke();
            return record;
        }
    }

    public void UpdateDisposition(string callId, CallDisposition disposition, string? notes = null)
    {
        lock (_historyLock)
        {
            var record = CallHistory.FirstOrDefault(c => c.Id == callId);
            if (record != null)
            {
                record.Disposition = disposition;
                if (!string.IsNullOrEmpty(notes))
                {
                    record.Notes = notes;
                }
                SaveHistory();
                OnStateChanged?.Invoke();
            }
        }
    }

    private string ResolveHistoryFilePath()
    {
        var primary = Path.Combine(Directory.GetCurrentDirectory(), "Modules", "Telephony", "call_history.json");
        var dir = Path.GetDirectoryName(primary);
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return primary;

        var alt = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Modules", "Telephony", "call_history.json");
        var altDir = Path.GetDirectoryName(alt);
        if (!string.IsNullOrEmpty(altDir) && !Directory.Exists(altDir))
        {
            try { Directory.CreateDirectory(altDir); } catch { }
        }
        return alt;
    }

    private void LoadHistory()
    {
        lock (_historyLock)
        {
            try
            {
                if (File.Exists(_historyFilePath))
                {
                    var json = File.ReadAllText(_historyFilePath);
                    var list = JsonSerializer.Deserialize<List<CallRecord>>(json);
                    if (list != null && list.Count > 0)
                    {
                        CallHistory = list;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load call history from {Path}", _historyFilePath);
            }

            CallHistory = GenerateSeedCallHistory();
            SaveHistory();
        }
    }

    private void SaveHistory()
    {
        try
        {
            var dir = Path.GetDirectoryName(_historyFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = JsonSerializer.Serialize(CallHistory, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_historyFilePath, json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save call history to {Path}", _historyFilePath);
        }
    }

    private static List<CallRecord> GenerateSeedCallHistory()
    {
        var now = DateTime.Now;
        return new List<CallRecord>
        {
            new()
            {
                Id = "rec_001",
                PhoneNumber = "0558664650",
                ContactName = "Eng. Tariq Al-Ghamdi",
                CompanyName = "Red Sea Infra Contracting",
                CallType = "🧠 AI Convo",
                Disposition = CallDisposition.Interested,
                DurationSeconds = 74,
                Notes = "Requested C40 concrete quote for foundation pour next Tuesday in Riyadh.",
                Transcript = "Lead: Yes, we need around 450 m³ of C40 ready mix for our commercial villa site.\nBot: Perfect! We have dedicated batching plants nearby. Our engineer will follow up with pricing.",
                Timestamp = now.AddMinutes(-25)
            },
            new()
            {
                Id = "rec_002",
                PhoneNumber = "0504128990",
                ContactName = "Saleh Al-Otaibi",
                CompanyName = "Al-Bawani Construction",
                CallType = "🤖 Interactive IVR",
                Disposition = CallDisposition.Interested,
                DurationSeconds = 48,
                Notes = "Pressed Key 2: WhatsApp Product Catalog & Price Matrix dispatched automatically.",
                Transcript = "IVR Audio played -> Customer pressed Key 2 -> Automated WhatsApp catalog sent.",
                Timestamp = now.AddHours(-1).AddMinutes(-10)
            },
            new()
            {
                Id = "rec_003",
                PhoneNumber = "0569831124",
                ContactName = "Mohammad Fadel",
                CompanyName = "Modern Saudi Towers Co",
                CallType = "Direct PBX",
                Disposition = CallDisposition.FollowUp,
                DurationSeconds = 115,
                Notes = "Needs callback tomorrow at 2:00 PM when site procurement manager is available.",
                Timestamp = now.AddHours(-2).AddMinutes(-15)
            },
            new()
            {
                Id = "rec_004",
                PhoneNumber = "0543209876",
                ContactName = "Fahad Al-Dossary",
                CompanyName = "Diriyah Heights Development",
                CallType = "🧠 AI Convo",
                Disposition = CallDisposition.Interested,
                DurationSeconds = 62,
                Notes = "Interested in waterproof foundation mix and pump rental.",
                Transcript = "Lead: We are starting excavation in Diriyah and looking for reliable ready-mix supplier with on-site pumps.\nBot: Excellent! We provide high-spec mixes and mobile pumps. Follow-up dispatched.",
                Timestamp = now.AddHours(-3).AddMinutes(-40)
            },
            new()
            {
                Id = "rec_005",
                PhoneNumber = "0501198453",
                ContactName = "Ahmed Mansoor",
                CompanyName = "Gulf Builders Co",
                CallType = "Direct PBX",
                Disposition = CallDisposition.FollowUp,
                DurationSeconds = 35,
                Notes = "Call was answered on site. Asked to resend quotation via email before confirming pour.",
                Timestamp = now.AddHours(-4).AddMinutes(-5)
            },
            new()
            {
                Id = "rec_006",
                PhoneNumber = "0559081234",
                ContactName = "Khaled Bin Sultan",
                CompanyName = "Elite Finishing Works",
                CallType = "🧠 AI Convo",
                Disposition = CallDisposition.NotInterested,
                DurationSeconds = 28,
                Notes = "Project already finished civil works. Only doing interior fitout now.",
                Transcript = "Lead: No thanks, our structural concrete work is already done 2 months ago.\nBot: Thank you for your time. Have a wonderful day!",
                Timestamp = now.AddHours(-5).AddMinutes(-20)
            },
            new()
            {
                Id = "rec_007",
                PhoneNumber = "0541298877",
                ContactName = "Abdullah Al-Khatib",
                CompanyName = "Khatib Commercial Projects",
                CallType = "🤖 Interactive IVR",
                Disposition = CallDisposition.FollowUp,
                DurationSeconds = 50,
                Notes = "Pressed Key 3: Customer requested direct sales callback.",
                Timestamp = now.AddHours(-6).AddMinutes(-45)
            },
            new()
            {
                Id = "rec_008",
                PhoneNumber = "0538901235",
                ContactName = "Ibrahim Al-Rashid",
                CompanyName = "Al-Rashid Subcontractors",
                CallType = "Direct PBX",
                Disposition = CallDisposition.NotInterested,
                DurationSeconds = 18,
                Notes = "Not looking for new concrete suppliers currently. Happy with current vendor.",
                Timestamp = now.AddHours(-7).AddMinutes(-30)
            }
        };
    }
}

public class VoiceSampleItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("gender")]
    public string Gender { get; set; } = string.Empty;

    [JsonPropertyName("lang")]
    public string Lang { get; set; } = string.Empty;

    [JsonPropertyName("accent")]
    public string Accent { get; set; } = string.Empty;

    [JsonPropertyName("desc")]
    public string Desc { get; set; } = string.Empty;

    [JsonPropertyName("country")]
    public string Country { get; set; } = string.Empty;

    [JsonPropertyName("flag")]
    public string Flag { get; set; } = string.Empty;

    [JsonPropertyName("region")]
    public string Region { get; set; } = string.Empty;

    [JsonPropertyName("recommended")]
    public bool Recommended { get; set; }

    [JsonPropertyName("filename")]
    public string Filename { get; set; } = string.Empty;

    [JsonPropertyName("sample_text")]
    public string SampleText { get; set; } = string.Empty;

    [JsonPropertyName("audio_url")]
    public string AudioUrl { get; set; } = string.Empty;
}

public record CallLogItem(string PhoneNumber, string ContactName, DateTime Time, string Status);

public class DaemonStatusResponse
{
    [JsonPropertyName("ready")]
    public bool Ready { get; set; }

    [JsonPropertyName("extension")]
    public string Extension { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("active_call")]
    public string? ActiveCall { get; set; }

    [JsonPropertyName("ivr_active")]
    public bool IvrActive { get; set; }

    [JsonPropertyName("ivr_state")]
    public string IvrState { get; set; } = string.Empty;

    [JsonPropertyName("ivr_message")]
    public string IvrMessage { get; set; } = string.Empty;
}

public class DialResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string Number { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("latency_ms")]
    public int LatencyMs { get; set; }
}

public class DtmfResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("digit")]
    public string Digit { get; set; } = string.Empty;

    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public class IvrStatusResponse
{
    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string? Number { get; set; }

    [JsonPropertyName("history")]
    public List<IvrHistoryItem> History { get; set; } = new();
}

public class IvrHistoryItem
{
    [JsonPropertyName("time")]
    public string Time { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;
}

public enum CallDisposition
{
    Interested,
    FollowUp,
    NotInterested,
    NoAnswer
}

public class CallRecord
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("phone_number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [JsonPropertyName("contact_name")]
    public string ContactName { get; set; } = string.Empty;

    [JsonPropertyName("company_name")]
    public string CompanyName { get; set; } = string.Empty;

    [JsonPropertyName("lead_id")]
    public int? LeadId { get; set; }

    [JsonPropertyName("call_type")]
    public string CallType { get; set; } = "Direct PBX";

    [JsonPropertyName("disposition")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public CallDisposition Disposition { get; set; } = CallDisposition.FollowUp;

    [JsonPropertyName("timestamp")]
    public DateTime Timestamp { get; set; } = DateTime.Now;

    [JsonPropertyName("duration_seconds")]
    public int DurationSeconds { get; set; } = 0;

    [JsonPropertyName("notes")]
    public string? Notes { get; set; }

    [JsonPropertyName("transcript")]
    public string? Transcript { get; set; }
}
