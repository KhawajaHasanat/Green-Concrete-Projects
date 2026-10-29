using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MeedScraper.Services;

public class ChromeTab : IAsyncDisposable
{
    private readonly string _targetId;
    private string _webSocketUrl;
    private readonly HttpClient _httpClient;
    private readonly ILogger _logger;
    private readonly int _debugPort;
    private ClientWebSocket? _webSocket;
    private int _messageId = 1;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pendingRequests = new();
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;

    public string TargetId => _targetId;

    public ChromeTab(string targetId, string webSocketUrl, HttpClient httpClient, ILogger logger, int debugPort = 9223)
    {
        _targetId = targetId;
        _webSocketUrl = webSocketUrl;
        _httpClient = httpClient;
        _logger = logger;
        _debugPort = debugPort;
    }

    public async Task ConnectAsync()
    {
        if (_webSocket != null)
        {
            try { _receiveCts?.Cancel(); _webSocket.Dispose(); } catch { }
        }

        _webSocket = new ClientWebSocket();
        await _webSocket.ConnectAsync(new Uri(_webSocketUrl), CancellationToken.None);
        
        _receiveCts = new CancellationTokenSource();
        _receiveTask = Task.Run(() => ReceiveLoopAsync(_receiveCts.Token));

        // Enable Page and Runtime domains
        await SendCommandAsync("Page.enable");
        await SendCommandAsync("Runtime.enable");
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[1024 * 64];
        var ms = new MemoryStream();

        while (!ct.IsCancellationRequested && _webSocket != null && _webSocket.State == WebSocketState.Open)
        {
            try
            {
                var result = await _webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (result.MessageType == WebSocketMessageType.Close) break;

                ms.Write(buffer, 0, result.Count);

                if (result.EndOfMessage)
                {
                    var bytes = ms.ToArray();
                    ms.SetLength(0);
                    ms.Position = 0;
                    ProcessCdpPayload(bytes);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogDebug("CDP ReceiveLoop connection closed: {Msg}", ex.Message);
                break;
            }
        }
    }

    private void ProcessCdpPayload(byte[] bytes)
    {
        try
        {
            var text = Encoding.UTF8.GetString(bytes);
            if (text.Length < 300) _logger.LogTrace("CDP In: {Text}", text);

            var reader = new Utf8JsonReader(bytes);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.StartObject)
                {
                    using var doc = JsonDocument.ParseValue(ref reader);
                    var root = doc.RootElement;

                    if (root.TryGetProperty("id", out var idProp) && idProp.TryGetInt32(out var id))
                    {
                        if (_pendingRequests.TryRemove(id, out var tcs))
                        {
                            if (root.TryGetProperty("error", out var errProp))
                            {
                                _logger.LogWarning("CDP Response Error on ID {Id}: {Error}", id, errProp.GetRawText());
                            }

                            JsonNode? resultNode = null;
                            if (root.TryGetProperty("result", out var resProp))
                            {
                                resultNode = JsonNode.Parse(resProp.GetRawText());
                            }

                            tcs.TrySetResult(resultNode);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Error parsing CDP message: {Ex}", ex.Message);
        }
    }

    public async Task<JsonNode?> SendCommandAsync(string method, object? parameters = null, int timeoutMs = 45000)
    {
        if (_webSocket == null || _webSocket.State != WebSocketState.Open)
        {
            await ConnectAsync();
        }

        var id = Interlocked.Increment(ref _messageId);
        _logger.LogTrace("CDP Out: {Method} (ID: {Id})", method, id);
        var tcs = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingRequests[id] = tcs;

        var request = new
        {
            id = id,
            method = method,
            @params = parameters ?? new { }
        };

        var json = JsonSerializer.Serialize(request);
        var bytes = Encoding.UTF8.GetBytes(json);
        await _webSocket!.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);

        using var cts = new CancellationTokenSource(timeoutMs);
        using (cts.Token.Register(() => tcs.TrySetCanceled()))
        {
            try
            {
                return await tcs.Task;
            }
            catch (TaskCanceledException)
            {
                _pendingRequests.TryRemove(id, out _);
                throw new TimeoutException($"Timed out after {timeoutMs}ms waiting for CDP response '{method}' (ID: {id})");
            }
        }
    }

    public async Task NavigateAsync(string url, int waitMs = 5000)
    {
        try
        {
            await SendCommandAsync("Page.navigate", new { url }, 20000);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Page.navigate notice for {Url}: {Msg}. Continuing after wait...", url, ex.Message);
        }
        await Task.Delay(waitMs);
    }

    public async Task<T?> EvaluateAsync<T>(string expression, int timeoutMs = 25000)
    {
        try
        {
            var result = await SendCommandAsync("Runtime.evaluate", new
            {
                expression = expression,
                returnByValue = true,
                awaitPromise = true
            }, timeoutMs);

            if (result?["result"]?["value"] != null)
            {
                var val = result["result"]!["value"];
                if (val != null)
                {
                    var str = val.ToString();
                    if (typeof(T) == typeof(bool) && bool.TryParse(str, out var b)) return (T)(object)b;
                    if (typeof(T) == typeof(string)) return (T)(object)str;
                    var valueJson = val.ToJsonString();
                    return JsonSerializer.Deserialize<T>(valueJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug("EvaluateAsync notice: {Msg}", ex.Message);
        }

        return default;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            _receiveCts?.Cancel();
            if (_webSocket != null)
            {
                if (_webSocket.State == WebSocketState.Open)
                {
                    await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                }
                _webSocket.Dispose();
            }

            // Close tab via HTTP (using IPv4 127.0.0.1)
            await _httpClient.GetAsync($"http://127.0.0.1:{_debugPort}/json/close/{_targetId}");
        }
        catch { }
    }
}

public class ChromeAutomationClient : IAsyncDisposable
{
    private Process? _chromeProcess;
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly ILogger<ChromeAutomationClient> _logger;
    public int ActivePort { get; private set; } = 9223;

    public ChromeAutomationClient(ILogger<ChromeAutomationClient> logger)
    {
        _logger = logger;
    }

    public async Task StartAsync(bool headless = true, string? executablePath = null)
    {
        var chromePath = executablePath;
        if (string.IsNullOrEmpty(chromePath) || !File.Exists(chromePath))
        {
            if (File.Exists(@"C:\Program Files\Google\Chrome\Application\chrome.exe"))
                chromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
            else if (File.Exists(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"))
                chromePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
            else
                throw new FileNotFoundException("Chrome/Edge binary not found.");
        }

        // Candidate ports to attempt in sequence: if one is occupied or locked, auto-fallback to next
        int[] candidatePorts = [9223, 9224, 9225, 9226, 9222, 9227, 9228, 9229, 9230];
        
        // Base profile directory: prioritize AppContext.BaseDirectory so permissions match running app
        var baseTemp = Path.Combine(AppContext.BaseDirectory, "ChromeProfiles");
        try
        {
            if (!Directory.Exists(baseTemp)) Directory.CreateDirectory(baseTemp);
        }
        catch
        {
            baseTemp = Path.Combine(Path.GetTempPath(), "MeedChromeProfiles");
            if (!Directory.Exists(baseTemp)) Directory.CreateDirectory(baseTemp);
        }

        List<string> attemptErrors = new();

        foreach (var port in candidatePorts)
        {
            _logger.LogInformation("🔄 Attempting Chrome launch on DevTools port {Port}...", port);

            // Dedicated isolated profile per port to prevent SingletonLock collisions across instances
            var profileDir = Path.Combine(baseTemp, $"Profile_{port}");
            try
            {
                if (!Directory.Exists(profileDir)) Directory.CreateDirectory(profileDir);
                var lockFile = Path.Combine(profileDir, "SingletonLock");
                if (File.Exists(lockFile)) File.Delete(lockFile);
                var cookieFile = Path.Combine(profileDir, "SingletonCookie");
                if (File.Exists(cookieFile)) File.Delete(cookieFile);
                var socketFile = Path.Combine(profileDir, "SingletonSocket");
                if (File.Exists(socketFile)) File.Delete(socketFile);
            }
            catch (Exception ex)
            {
                _logger.LogDebug("Notice cleaning profile {Dir}: {Msg}", profileDir, ex.Message);
            }

            _logger.LogInformation("Launching Chrome on port {Port} with profile: {Profile}", port, profileDir);

            var psi = new ProcessStartInfo
            {
                FileName = chromePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            // Using ArgumentList ensures correct Win32 command line escaping without quote-misalignment
            psi.ArgumentList.Add($"--user-data-dir={profileDir}");
            psi.ArgumentList.Add($"--remote-debugging-port={port}");
            psi.ArgumentList.Add("--remote-allow-origins=*");
            psi.ArgumentList.Add("--no-sandbox");
            psi.ArgumentList.Add("--disable-setuid-sandbox");
            if (headless) psi.ArgumentList.Add("--headless=new");
            psi.ArgumentList.Add("--disable-gpu");
            psi.ArgumentList.Add("--disable-software-rasterizer");
            psi.ArgumentList.Add("--disable-dev-shm-usage");
            psi.ArgumentList.Add("--disable-extensions");
            psi.ArgumentList.Add("--no-first-run");
            psi.ArgumentList.Add("--no-default-browser-check");
            psi.ArgumentList.Add("--disable-background-networking");
            psi.ArgumentList.Add("--disable-sync");
            psi.ArgumentList.Add("about:blank");

            try
            {
                _chromeProcess = new Process { StartInfo = psi };
                _chromeProcess.OutputDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) _logger.LogDebug("[Chrome Out] {Data}", e.Data); };
                _chromeProcess.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) _logger.LogWarning("[Chrome Err] {Data}", e.Data); };
                
                _chromeProcess.Start();
                _chromeProcess.BeginOutputReadLine();
                _chromeProcess.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to start Chrome process on port {Port}: {Msg}", port, ex.Message);
                attemptErrors.Add($"Port {port}: Process.Start failed ({ex.Message})");
                continue;
            }

            // Probe DevTools endpoint for up to 6 seconds (12 iterations x 500ms)
            var connected = false;
            for (int i = 0; i < 12; i++)
            {
                if (_chromeProcess != null && _chromeProcess.HasExited)
                {
                    _logger.LogWarning("Chrome process on port {Port} exited immediately with exit code {Code}.", port, _chromeProcess.ExitCode);
                    attemptErrors.Add($"Port {port}: Chrome exited with code {_chromeProcess.ExitCode}");
                    break;
                }

                try
                {
                    // Check IPv4 127.0.0.1
                    var res = await _httpClient.GetAsync($"http://127.0.0.1:{port}/json/version");
                    if (res.IsSuccessStatusCode)
                    {
                        ActivePort = port;
                        _logger.LogInformation("✅ Chrome CDP debugging port is ACTIVE and connected on port {Port}!", port);
                        return;
                    }
                    else
                    {
                        _logger.LogDebug("Probe port {Port} returned status {Status}", port, res.StatusCode);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogTrace("Probe port {Port} attempt {I}: {Ex}", port, i, ex.Message);
                }

                await Task.Delay(500);
            }

            if (!connected)
            {
                _logger.LogWarning("⚠️ Port {Port} did not respond within 6s. Terminating instance and auto-trying next port...", port);
                try
                {
                    if (_chromeProcess != null && !_chromeProcess.HasExited)
                    {
                        _chromeProcess.Kill(true);
                        _chromeProcess.Dispose();
                        _chromeProcess = null;
                    }
                }
                catch { }
            }
        }

        throw new TimeoutException($"Failed to connect to Chrome DevTools on any candidate port ({string.Join(", ", candidatePorts)}). Details: {string.Join(" | ", attemptErrors)}");
    }

    public async Task CloseDanglingTabsAsync(string keepTargetId)
    {
        try
        {
            var response = await _httpClient.GetAsync($"http://127.0.0.1:{ActivePort}/json/list");
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync();
                var items = JsonNode.Parse(json)?.AsArray();
                if (items != null)
                {
                    foreach (var item in items)
                    {
                        var id = item?["id"]?.GetValue<string>();
                        var type = item?["type"]?.GetValue<string>();
                        if (type == "page" && !string.IsNullOrEmpty(id) && id != keepTargetId)
                        {
                            try { await _httpClient.GetAsync($"http://127.0.0.1:{ActivePort}/json/close/{id}"); } catch { }
                        }
                    }
                }
            }
        }
        catch { }
    }

    public async Task<ChromeTab> OpenNewTabAsync(string url = "about:blank")
    {
        var response = await _httpClient.PutAsync($"http://127.0.0.1:{ActivePort}/json/new?{Uri.EscapeDataString(url)}", null);
        var json = await response.Content.ReadAsStringAsync();
        var node = JsonNode.Parse(json)!;

        var targetId = node["id"]!.GetValue<string>();
        var wsUrl = node["webSocketDebuggerUrl"]!.GetValue<string>().Replace("localhost", "127.0.0.1");

        var tab = new ChromeTab(targetId, wsUrl, _httpClient, _logger, ActivePort);
        await tab.ConnectAsync();
        return tab;
    }

    public async Task<ChromeTab> GetOrCreateMainTabAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync($"http://127.0.0.1:{ActivePort}/json/list");
            var json = await response.Content.ReadAsStringAsync();
            var list = JsonNode.Parse(json)!.AsArray();

            foreach (var item in list)
            {
                if (item?["type"]?.GetValue<string>() == "page" && item["webSocketDebuggerUrl"] != null)
                {
                    var targetId = item["id"]!.GetValue<string>();
                    var wsUrl = item["webSocketDebuggerUrl"]!.GetValue<string>().Replace("localhost", "127.0.0.1");
                    var tab = new ChromeTab(targetId, wsUrl, _httpClient, _logger, ActivePort);
                    await tab.ConnectAsync();
                    return tab;
                }
            }
        }
        catch { }

        return await OpenNewTabAsync("about:blank");
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            _httpClient.Dispose();
            if (_chromeProcess != null && !_chromeProcess.HasExited)
            {
                _chromeProcess.Kill(true);
                _chromeProcess.Dispose();
            }
        }
        catch { }
        return ValueTask.CompletedTask;
    }
}
