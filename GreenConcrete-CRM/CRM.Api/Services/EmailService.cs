using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Utils;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace CRM.Api.Services;

// ── DTOs ────────────────────────────────────────────────────────────────────

public record EmailTemplateDto(
    int Id,
    string Name,
    string Subject,
    string HtmlBody,
    string Category,
    string? PlaceholderHints,
    bool IsActive,
    string? CreatedByName,
    DateTime CreatedAt);

public record EmailLogDto(
    int Id,
    int? LeadId,
    int? ContactId,
    string? ContactName,
    string? CompanyName,
    int? TemplateId,
    string? TemplateName,
    string ToEmail,
    string? ToName,
    string? FromEmail,
    string? FromName,
    string Subject,
    string HtmlBody,
    string Status,
    string? ErrorMessage,
    string? SentByName,
    DateTime SentAt);

public record SendEmailRequest(
    string ToEmail,
    string? ToName,
    string Subject,
    string HtmlBody,
    int? LeadId = null,
    int? ContactId = null,
    int? TemplateId = null,
    string? FromEmail = null,
    string? FromName = null);

public record CreateEmailTemplateRequest(
    string Name,
    string Subject,
    string HtmlBody,
    string Category,
    string? PlaceholderHints = null);

public record UpdateEmailTemplateRequest(
    string Name,
    string Subject,
    string HtmlBody,
    string Category,
    string? PlaceholderHints = null,
    bool IsActive = true);

public record SmtpSettingsDto(
    string SmtpHost,
    int SmtpPort,
    string SmtpUser,
    string SmtpPassword,
    string SenderEmail,
    string SenderName,
    bool EnableSsl);

// ── Interface ───────────────────────────────────────────────────────────────

public interface IEmailService
{
    Task<(bool Success, EmailLogDto? Log, string? Error)> SendEmailAsync(SendEmailRequest request, int userId = 0);
    Task<List<EmailLogDto>> GetEmailLogsAsync(int? leadId = null, int? contactId = null, string? search = null, string? status = null, int pageSize = 100);
    Task<List<EmailTemplateDto>> GetTemplatesAsync(string? category = null, bool activeOnly = true);
    Task<EmailTemplateDto?> GetTemplateByIdAsync(int id);
    Task<EmailTemplateDto> CreateTemplateAsync(CreateEmailTemplateRequest request, int userId);
    Task<EmailTemplateDto?> UpdateTemplateAsync(int id, UpdateEmailTemplateRequest request);
    Task<bool> DeleteTemplateAsync(int id);
    Task<SmtpSettingsDto> GetSmtpSettingsAsync();
    Task<(bool Success, string? Error)> SaveSmtpSettingsAsync(SmtpSettingsDto settings);
    Task<(bool Success, string? Message)> TestSmtpConnectionAsync(SmtpSettingsDto settings);
    Task<MicrosoftOAuthStatusDto> GetMicrosoftOAuthStatusAsync();
    Task<MicrosoftDeviceCodeResponse?> StartMicrosoftDeviceCodeAsync();
    Task<(bool Success, string Message, string? AccountEmail)> PollMicrosoftDeviceCodeTokenAsync(string deviceCode);
    Task<(bool Success, string? Error)> DisconnectMicrosoftOAuthAsync();
    Task<(bool Success, string? Message)> TestMicrosoftGraphSendAsync(string targetEmail, int userId = 0);
    Task<(bool Success, string? Error)> SaveMicrosoftOAuthSettingsAsync(SaveMicrosoftOAuthSettingsRequest request);
}

// ── Service ─────────────────────────────────────────────────────────────────

public class EmailService : IEmailService
{
    private readonly CrmDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;
    private readonly IWebHostEnvironment _env;
    private readonly IHttpClientFactory _httpClientFactory;

    public EmailService(
        CrmDbContext db,
        IConfiguration config,
        ILogger<EmailService> logger,
        IWebHostEnvironment env,
        IHttpClientFactory httpClientFactory)
    {
        _db = db;
        _config = config;
        _logger = logger;
        _env = env;
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>Send an email via SMTP or Microsoft Graph API and log it in the database.</summary>
    public async Task<(bool Success, EmailLogDto? Log, string? Error)> SendEmailAsync(SendEmailRequest request, int userId = 0)
    {
        var isMsConnected = string.Equals(_config["Email:MicrosoftOAuth:IsConnected"], "true", StringComparison.OrdinalIgnoreCase);
        var activeProvider = _config["Email:ActiveProvider"] ?? (isMsConnected ? "MicrosoftOAuth" : "SMTP");

        // Ensure valid userId to prevent FK_EmailLogs_AppUsers foreign key constraint violations
        if (userId <= 0)
        {
            var fallbackId = await _db.AppUsers.AsNoTracking().Where(u => u.IsActive).Select(u => u.Id).FirstOrDefaultAsync();
            userId = fallbackId > 0 ? fallbackId : 1;
        }

        var senderEmail = !string.IsNullOrWhiteSpace(request.FromEmail)
            ? request.FromEmail.Trim()
            : (activeProvider == "MicrosoftOAuth" && isMsConnected
                ? (_config["Email:MicrosoftOAuth:AccountEmail"] ?? "sales@greenconcrete.sa")
                : (_config["Email:SenderEmail"] ?? _config["Email:SmtpUser"] ?? "sales@greenconcrete.sa"));

        var senderName = !string.IsNullOrWhiteSpace(request.FromName)
            ? request.FromName.Trim()
            : (activeProvider == "MicrosoftOAuth" && isMsConnected
                ? (_config["Email:MicrosoftOAuth:AccountName"] ?? "Green Concrete Sales Team")
                : (_config["Email:SenderName"] ?? "Green Concrete Sales Team"));

        // Convert body to branded HTML if not already HTML
        var finalHtml = EmailFormatter.ToBrandedHtml(request.HtmlBody, request.Subject, senderName);

        // Create log entry first
        var log = new EmailLog
        {
            LeadId = request.LeadId,
            ContactId = request.ContactId,
            TemplateId = request.TemplateId,
            SentByUserId = userId,
            FromEmail = senderEmail,
            FromName = senderName,
            ToEmail = request.ToEmail,
            ToName = request.ToName,
            Subject = request.Subject,
            HtmlBody = finalHtml,
            Status = "Sending",
            SentAt = DateTime.UtcNow
        };

        try
        {
            _db.EmailLogs.Add(log);
            await _db.SaveChangesAsync();
        }
        catch (Exception dbEx)
        {
            _logger.LogWarning(dbEx, "Initial EmailLog DB save skipped or failed; proceeding with dispatch.");
        }

        if (activeProvider == "MicrosoftOAuth" && isMsConnected)
        {
            return await SendViaMicrosoftGraphAsync(request, log, senderEmail, senderName, finalHtml, userId);
        }

        return await SendViaSmtpAsync(request, log, senderEmail, senderName, finalHtml, userId);
    }

    private async Task<(bool Success, EmailLogDto? Log, string? Error)> SendViaSmtpAsync(
        SendEmailRequest request, EmailLog log, string senderEmail, string senderName, string finalHtml, int userId)
    {
        var smtpHost = _config["Email:SmtpHost"];
        var smtpPort = int.TryParse(_config["Email:SmtpPort"], out var p) ? p : 587;
        var smtpUser = _config["Email:SmtpUser"];
        var smtpPass = _config["Email:SmtpPassword"];
        var enableSsl = _config["Email:EnableSsl"]?.ToLower() != "false";

        try
        {
            if (string.IsNullOrWhiteSpace(smtpHost))
            {
                log.Status = "Failed";
                log.ErrorMessage = "SMTP is not configured. Please configure your mail server in the Email Module Setup.";
                if (log.Id > 0) try { await _db.SaveChangesAsync(); } catch { }
                return (false, MapToDto(log), log.ErrorMessage);
            }

            using var client = new MailKit.Net.Smtp.SmtpClient();
            client.ServerCertificateValidationCallback = (s, c, h, e) => true;
            client.Timeout = 25000;

            var secureSocketOptions = smtpPort switch
            {
                465 => SecureSocketOptions.SslOnConnect,
                587 => SecureSocketOptions.StartTls,
                25 => SecureSocketOptions.StartTlsWhenAvailable,
                _ => enableSsl ? SecureSocketOptions.Auto : SecureSocketOptions.None
            };

            await client.ConnectAsync(smtpHost.Trim(), smtpPort, secureSocketOptions);

            if (!string.IsNullOrWhiteSpace(smtpUser) && !string.IsNullOrWhiteSpace(smtpPass))
            {
                await client.AuthenticateAsync(smtpUser.Trim(), smtpPass);
            }

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(request.ToName ?? request.ToEmail, request.ToEmail));
            message.Subject = request.Subject;

            var bodyBuilder = new BodyBuilder { HtmlBody = finalHtml };
            message.Body = bodyBuilder.ToMessageBody();

            await client.SendAsync(message);
            await client.DisconnectAsync(true);

            log.Status = "Sent";
            if (log.Id > 0) try { await _db.SaveChangesAsync(); } catch { }

            _logger.LogInformation("Email sent successfully via SMTP to {To} from {From} | Subject: {Subject}",
                request.ToEmail, senderEmail, request.Subject);

            if (request.LeadId.HasValue)
            {
                try
                {
                    var activity = new Activity
                    {
                        LeadId = request.LeadId.Value,
                        AssignedToId = userId > 0 ? userId : null,
                        Type = CRM.Shared.Enums.ActivityType.Email,
                        Subject = $"Email Sent: {request.Subject}",
                        Description = $"Outbound email sent to {request.ToName ?? request.ToEmail} ({request.ToEmail}) from {senderName} ({senderEmail})",
                        IsCompleted = true,
                        CompletedDate = DateTime.UtcNow,
                        CreatedAt = DateTime.UtcNow
                    };
                    _db.Activities.Add(activity);

                    var lead = await _db.Leads.FindAsync(request.LeadId.Value);
                    if (lead != null)
                    {
                        lead.LastActivityAt = DateTime.UtcNow;
                        lead.UpdatedAt = DateTime.UtcNow;
                    }
                    await _db.SaveChangesAsync();
                }
                catch (Exception actEx)
                {
                    _logger.LogWarning(actEx, "Failed to record lead activity for sent email.");
                }
            }

            return (true, MapToDto(log), null);
        }
        catch (MailKit.Security.AuthenticationException authEx)
        {
            _logger.LogError(authEx, "SMTP Authentication Failed for {User} on {Host}", smtpUser, smtpHost);
            var err = authEx.Message.Contains("535") || authEx.Message.Contains("5.7.3")
                ? $"Microsoft 365 Authentication Failed (535 5.7.3): SMTP AUTH is disabled for '{smtpUser}' in M365 Admin Center, or Multi-Factor Authentication requires an App Password / Modern Auth (Sign in with Microsoft)."
                : $"SMTP Authentication Failed: {authEx.Message}";
            log.Status = "Failed";
            log.ErrorMessage = err;
            if (log.Id > 0) try { await _db.SaveChangesAsync(); } catch { }
            return (false, MapToDto(log), err);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email via SMTP to {To}", request.ToEmail);
            log.Status = "Failed";
            log.ErrorMessage = ex.Message;
            if (log.Id > 0) try { await _db.SaveChangesAsync(); } catch { }
            return (false, MapToDto(log), ex.Message);
        }
    }

    private async Task<(bool Success, EmailLogDto? Log, string? Error)> SendViaMicrosoftGraphAsync(
        SendEmailRequest request, EmailLog log, string senderEmail, string senderName, string finalHtml, int userId)
    {
        try
        {
            var clientId = _config["Email:MicrosoftOAuth:ClientId"] ?? "04b07795-8ddb-461a-bbee-02f9e1bf7b46";
            var tenantId = _config["Email:MicrosoftOAuth:TenantId"] ?? "consumers";
            var refreshToken = _config["Email:MicrosoftOAuth:RefreshToken"] ?? "";
            var clientSecret = _config["Email:MicrosoftOAuth:ClientSecret"];

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                log.Status = "Failed";
                log.ErrorMessage = "Microsoft Account is not linked. Please connect your Microsoft Account in Email Settings.";
                await _db.SaveChangesAsync();
                return (false, MapToDto(log), log.ErrorMessage);
            }

            var accessToken = await GetFreshMicrosoftAccessTokenAsync(clientId, tenantId, refreshToken, clientSecret);
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                log.Status = "Failed";
                log.ErrorMessage = "Failed to obtain valid Microsoft access token. Please re-authenticate your Microsoft account.";
                await _db.SaveChangesAsync();
                return (false, MapToDto(log), log.ErrorMessage);
            }

            var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            var sendMailPayload = new
            {
                message = new
                {
                    subject = request.Subject,
                    body = new
                    {
                        contentType = "HTML",
                        content = finalHtml
                    },
                    toRecipients = new[]
                    {
                        new
                        {
                            emailAddress = new
                            {
                                address = request.ToEmail,
                                name = request.ToName ?? request.ToEmail
                            }
                        }
                    }
                },
                saveToSentItems = true
            };

            var resp = await client.PostAsJsonAsync("https://graph.microsoft.com/v1.0/me/sendMail", sendMailPayload);
            if (!resp.IsSuccessStatusCode)
            {
                var errBody = await resp.Content.ReadAsStringAsync();
                log.Status = "Failed";
                log.ErrorMessage = $"Microsoft Graph Send Error ({resp.StatusCode}): {errBody}";
                await _db.SaveChangesAsync();
                return (false, MapToDto(log), log.ErrorMessage);
            }

            log.Status = "Sent";
            await _db.SaveChangesAsync();

            _logger.LogInformation("Email sent successfully via Microsoft Graph to {To} | Subject: {Subject}",
                request.ToEmail, request.Subject);

            if (request.LeadId.HasValue)
            {
                var activity = new Activity
                {
                    LeadId = request.LeadId.Value,
                    AssignedToId = userId > 0 ? userId : null,
                    Type = CRM.Shared.Enums.ActivityType.Email,
                    Subject = $"Email Sent (Microsoft Graph): {request.Subject}",
                    Description = $"Outbound email dispatched via Microsoft Graph to {request.ToName ?? request.ToEmail} ({request.ToEmail}) from {senderName} ({senderEmail})",
                    IsCompleted = true,
                    CompletedDate = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow
                };
                _db.Activities.Add(activity);

                var lead = await _db.Leads.FindAsync(request.LeadId.Value);
                if (lead != null)
                {
                    lead.LastActivityAt = DateTime.UtcNow;
                    lead.UpdatedAt = DateTime.UtcNow;
                }
                await _db.SaveChangesAsync();
            }

            return (true, MapToDto(log), null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending email via Microsoft Graph API");
            log.Status = "Failed";
            log.ErrorMessage = ex.Message;
            await _db.SaveChangesAsync();
            return (false, MapToDto(log), ex.Message);
        }
    }

    private async Task<string?> GetFreshMicrosoftAccessTokenAsync(string clientId, string tenantId, string refreshToken, string? clientSecret)
    {
        try
        {
            var client = _httpClientFactory.CreateClient();
            var tokenEndpoint = $"https://login.microsoftonline.com/{tenantId}/oauth2/v2.0/token";

            var formParams = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = clientId,
                ["refresh_token"] = refreshToken,
                ["scope"] = "offline_access User.Read Mail.Send"
            };

            if (!string.IsNullOrWhiteSpace(clientSecret))
                formParams["client_secret"] = clientSecret;

            var content = new FormUrlEncodedContent(formParams);
            var resp = await client.PostAsync(tokenEndpoint, content);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync();
                _logger.LogWarning("Failed to refresh Microsoft OAuth token: {Error}", err);
                return null;
            }

            var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
            if (json.TryGetProperty("access_token", out var accessElem))
            {
                var newAccessToken = accessElem.GetString();
                if (json.TryGetProperty("refresh_token", out var refreshElem) && refreshElem.GetString() is { } newRefresh)
                {
                    _ = SaveMicrosoftOAuthTokensAsync(newAccessToken, newRefresh, json.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600);
                }
                return newAccessToken;
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error refreshing Microsoft OAuth token");
            return null;
        }
    }

    // ── Log Queries ─────────────────────────────────────────────────────────

    public async Task<List<EmailLogDto>> GetEmailLogsAsync(
        int? leadId = null, int? contactId = null, string? search = null, string? status = null, int pageSize = 100)
    {
        var query = _db.EmailLogs
            .Include(e => e.Contact)
            .Include(e => e.Template)
            .Include(e => e.SentBy)
            .Include(e => e.Lead)
            .AsNoTracking()
            .OrderByDescending(e => e.SentAt)
            .AsQueryable();

        if (leadId.HasValue)
            query = query.Where(e => e.LeadId == leadId.Value);

        if (contactId.HasValue)
            query = query.Where(e => e.ContactId == contactId.Value);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(e => e.Status == status);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(e =>
                e.ToEmail.ToLower().Contains(s) ||
                (e.ToName != null && e.ToName.ToLower().Contains(s)) ||
                e.Subject.ToLower().Contains(s));
        }

        return await query
            .Take(pageSize)
            .Select(e => new EmailLogDto(
                e.Id,
                e.LeadId,
                e.ContactId,
                e.Contact != null ? e.Contact.Name : null,
                e.Lead != null && e.Lead.Company != null ? e.Lead.Company.Name : null,
                e.TemplateId,
                e.Template != null ? e.Template.Name : null,
                e.ToEmail,
                e.ToName,
                e.FromEmail,
                e.FromName,
                e.Subject,
                e.HtmlBody,
                e.Status,
                e.ErrorMessage,
                e.SentBy != null ? e.SentBy.FirstName + " " + e.SentBy.LastName : null,
                e.SentAt))
            .ToListAsync();
    }

    // ── Template CRUD ───────────────────────────────────────────────────────

    public async Task<List<EmailTemplateDto>> GetTemplatesAsync(string? category = null, bool activeOnly = true)
    {
        var query = _db.EmailTemplates
            .Include(t => t.CreatedBy)
            .AsNoTracking()
            .OrderBy(t => t.Category)
            .ThenBy(t => t.Name)
            .AsQueryable();

        if (activeOnly)
            query = query.Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(category))
            query = query.Where(t => t.Category == category);

        return await query
            .Select(t => new EmailTemplateDto(
                t.Id,
                t.Name,
                t.Subject,
                t.HtmlBody,
                t.Category,
                t.PlaceholderHints,
                t.IsActive,
                t.CreatedBy != null ? t.CreatedBy.FirstName + " " + t.CreatedBy.LastName : null,
                t.CreatedAt))
            .ToListAsync();
    }

    public async Task<EmailTemplateDto?> GetTemplateByIdAsync(int id)
    {
        return await _db.EmailTemplates
            .Include(t => t.CreatedBy)
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new EmailTemplateDto(
                t.Id,
                t.Name,
                t.Subject,
                t.HtmlBody,
                t.Category,
                t.PlaceholderHints,
                t.IsActive,
                t.CreatedBy != null ? t.CreatedBy.FirstName + " " + t.CreatedBy.LastName : null,
                t.CreatedAt))
            .FirstOrDefaultAsync();
    }

    public async Task<EmailTemplateDto> CreateTemplateAsync(CreateEmailTemplateRequest request, int userId)
    {
        var entity = new EmailTemplate
        {
            Name = request.Name,
            Subject = request.Subject,
            HtmlBody = request.HtmlBody,
            Category = request.Category,
            PlaceholderHints = request.PlaceholderHints,
            CreatedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _db.EmailTemplates.Add(entity);
        await _db.SaveChangesAsync();

        return (await GetTemplateByIdAsync(entity.Id))!;
    }

    public async Task<EmailTemplateDto?> UpdateTemplateAsync(int id, UpdateEmailTemplateRequest request)
    {
        var entity = await _db.EmailTemplates.FindAsync(id);
        if (entity == null) return null;

        entity.Name = request.Name;
        entity.Subject = request.Subject;
        entity.HtmlBody = request.HtmlBody;
        entity.Category = request.Category;
        entity.PlaceholderHints = request.PlaceholderHints;
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return await GetTemplateByIdAsync(id);
    }

    public async Task<bool> DeleteTemplateAsync(int id)
    {
        var entity = await _db.EmailTemplates.FindAsync(id);
        if (entity == null) return false;

        _db.EmailTemplates.Remove(entity);
        await _db.SaveChangesAsync();
        return true;
    }

    // ── SMTP Setup & Connection Testing ─────────────────────────────────────

    public Task<SmtpSettingsDto> GetSmtpSettingsAsync()
    {
        var host = _config["Email:SmtpHost"] ?? "";
        var port = int.TryParse(_config["Email:SmtpPort"], out var p) ? p : 587;
        var user = _config["Email:SmtpUser"] ?? "";
        var pass = _config["Email:SmtpPassword"] ?? "";
        var senderEmail = _config["Email:SenderEmail"] ?? "sales@greenconcrete.sa";
        var senderName = _config["Email:SenderName"] ?? "Green Concrete Sales Team";
        var enableSsl = _config["Email:EnableSsl"]?.ToLower() != "false";

        return Task.FromResult(new SmtpSettingsDto(host, port, user, pass, senderEmail, senderName, enableSsl));
    }

    public async Task<(bool Success, string? Error)> SaveSmtpSettingsAsync(SmtpSettingsDto settings)
    {
        try
        {
            var appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
            if (!File.Exists(appSettingsPath))
                return (false, "appsettings.json file not found.");

            var jsonText = await File.ReadAllTextAsync(appSettingsPath);
            var rootNode = JsonNode.Parse(jsonText) as JsonObject;
            if (rootNode == null) return (false, "Failed to parse appsettings.json.");

            var emailNode = rootNode["Email"] as JsonObject ?? new JsonObject();
            emailNode["SmtpHost"] = settings.SmtpHost;
            emailNode["SmtpPort"] = settings.SmtpPort;
            emailNode["SmtpUser"] = settings.SmtpUser;
            emailNode["SmtpPassword"] = settings.SmtpPassword;
            emailNode["SenderEmail"] = settings.SenderEmail;
            emailNode["SenderName"] = settings.SenderName;
            emailNode["EnableSsl"] = settings.EnableSsl;
            emailNode["ActiveProvider"] = "SMTP";

            rootNode["Email"] = emailNode;

            var options = new JsonSerializerOptions { WriteIndented = true };
            await File.WriteAllTextAsync(appSettingsPath, rootNode.ToJsonString(options));

            _logger.LogInformation("SMTP Settings saved successfully.");
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save SMTP settings to appsettings.json");
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string? Message)> TestSmtpConnectionAsync(SmtpSettingsDto settings)
    {
        if (string.IsNullOrWhiteSpace(settings.SmtpHost))
            return (false, "SMTP Host is required.");

        try
        {
            using var client = new MailKit.Net.Smtp.SmtpClient();
            client.ServerCertificateValidationCallback = (s, c, h, e) => true;
            client.Timeout = 15000;

            var secureSocketOptions = settings.SmtpPort switch
            {
                465 => SecureSocketOptions.SslOnConnect,
                587 => SecureSocketOptions.StartTls,
                25 => SecureSocketOptions.StartTlsWhenAvailable,
                _ => settings.EnableSsl ? SecureSocketOptions.Auto : SecureSocketOptions.None
            };

            await client.ConnectAsync(settings.SmtpHost.Trim(), settings.SmtpPort, secureSocketOptions);

            if (!string.IsNullOrWhiteSpace(settings.SmtpUser) && !string.IsNullOrWhiteSpace(settings.SmtpPassword))
            {
                await client.AuthenticateAsync(settings.SmtpUser.Trim(), settings.SmtpPassword);
            }

            await client.DisconnectAsync(true);
            return (true, $"Connection and authentication successful with {settings.SmtpHost}:{settings.SmtpPort}!");
        }
        catch (MailKit.Security.AuthenticationException authEx)
        {
            if (authEx.Message.Contains("535") || authEx.Message.Contains("5.7.3"))
            {
                return (false, $"Authentication failed (535 5.7.3): Microsoft 365 requires SMTP AUTH to be enabled for '{settings.SmtpUser}' in M365 Admin Center (Users -> Active Users -> Mail -> Manage email apps -> Check Authenticated SMTP), or Modern Auth/App Password if MFA is enabled.");
            }
            return (false, $"SMTP Authentication Failed: {authEx.Message}");
        }
        catch (Exception ex)
        {
            return (false, $"Connection Failed: {ex.Message}");
        }
    }

    // ── Microsoft Modern Auth & Graph API Operations ────────────────────────

    public Task<MicrosoftOAuthStatusDto> GetMicrosoftOAuthStatusAsync()
    {
        var isConnected = string.Equals(_config["Email:MicrosoftOAuth:IsConnected"], "true", StringComparison.OrdinalIgnoreCase);
        var email = _config["Email:MicrosoftOAuth:AccountEmail"];
        var name = _config["Email:MicrosoftOAuth:AccountName"];
        var mode = _config["Email:ActiveProvider"] ?? (isConnected ? "MicrosoftOAuth" : "SMTP");
        var clientId = _config["Email:MicrosoftOAuth:ClientId"] ?? "04b07795-8ddb-461a-bbee-02f9e1bf7b46";
        var tenantId = _config["Email:MicrosoftOAuth:TenantId"] ?? "consumers";
        DateTime? connectedAt = DateTime.TryParse(_config["Email:MicrosoftOAuth:ConnectedAt"], out var dt) ? dt : null;

        return Task.FromResult(new MicrosoftOAuthStatusDto(isConnected, email, name, mode, clientId, tenantId, connectedAt));
    }

    public async Task<MicrosoftDeviceCodeResponse?> StartMicrosoftDeviceCodeAsync()
    {
        try
        {
            var clientId = _config["Email:MicrosoftOAuth:ClientId"] ?? "04b07795-8ddb-461a-bbee-02f9e1bf7b46";
            var tenantId = _config["Email:MicrosoftOAuth:TenantId"] ?? "consumers";

            var client = _httpClientFactory.CreateClient();
            var endpoint = $"https://login.microsoftonline.com/{tenantId}/oauth2/v2.0/devicecode";

            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["scope"] = "offline_access User.Read Mail.Send"
            });

            var resp = await client.PostAsync(endpoint, content);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync();
                _logger.LogWarning("Device code start failed: {Error}", err);
                return null;
            }

            var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
            return new MicrosoftDeviceCodeResponse(
                DeviceCode: json.GetProperty("device_code").GetString() ?? "",
                UserCode: json.GetProperty("user_code").GetString() ?? "",
                VerificationUri: json.TryGetProperty("verification_uri", out var vUri) ? vUri.GetString() ?? "https://microsoft.com/devicelogin" : "https://microsoft.com/devicelogin",
                ExpiresIn: json.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 900,
                Interval: json.TryGetProperty("interval", out var inv) ? inv.GetInt32() : 5,
                Message: json.TryGetProperty("message", out var msg) ? msg.GetString() ?? "" : ""
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception starting Microsoft Device Code flow");
            return null;
        }
    }

    public async Task<(bool Success, string Message, string? AccountEmail)> PollMicrosoftDeviceCodeTokenAsync(string deviceCode)
    {
        try
        {
            var clientId = _config["Email:MicrosoftOAuth:ClientId"] ?? "04b07795-8ddb-461a-bbee-02f9e1bf7b46";
            var tenantId = _config["Email:MicrosoftOAuth:TenantId"] ?? "consumers";

            var client = _httpClientFactory.CreateClient();
            var endpoint = $"https://login.microsoftonline.com/{tenantId}/oauth2/v2.0/token";

            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["client_id"] = clientId,
                ["device_code"] = deviceCode
            });

            var resp = await client.PostAsync(endpoint, content);
            var respBody = await resp.Content.ReadAsStringAsync();
            var json = JsonNode.Parse(respBody) as JsonObject;

            if (json == null)
                return (false, "Invalid response from Microsoft authentication endpoint.", null);

            if (json.TryGetPropertyValue("error", out var errNode) && errNode != null)
            {
                var err = errNode.ToString();
                if (err == "authorization_pending")
                {
                    return (false, "authorization_pending", null);
                }
                var errDesc = json.TryGetPropertyValue("error_description", out var dNode) ? dNode?.ToString() : err;
                return (false, errDesc ?? err, null);
            }

            var accessToken = json["access_token"]?.ToString() ?? "";
            var refreshToken = json["refresh_token"]?.ToString() ?? "";
            var expiresIn = json["expires_in"] != null ? json["expires_in"]!.GetValue<int>() : 3600;

            if (string.IsNullOrWhiteSpace(accessToken))
                return (false, "No access token returned from Microsoft.", null);

            // Fetch user profile from Microsoft Graph
            var graphClient = _httpClientFactory.CreateClient();
            graphClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var meResp = await graphClient.GetAsync("https://graph.microsoft.com/v1.0/me");
            string accountEmail = "";
            string accountName = "";

            if (meResp.IsSuccessStatusCode)
            {
                var meJson = await meResp.Content.ReadFromJsonAsync<JsonElement>();
                accountName = meJson.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "" : "";
                accountEmail = meJson.TryGetProperty("mail", out var m) && !string.IsNullOrWhiteSpace(m.GetString())
                    ? m.GetString()!
                    : (meJson.TryGetProperty("userPrincipalName", out var upn) ? upn.GetString() ?? "" : "");
            }

            if (string.IsNullOrWhiteSpace(accountEmail))
                accountEmail = _config["Email:MicrosoftOAuth:AccountEmail"] ?? "microsoft.user@outlook.com";

            // Persist credentials to appsettings.json
            await SaveMicrosoftOAuthProfileAsync(accountEmail, accountName, refreshToken, accessToken, expiresIn);

            return (true, $"Successfully connected Microsoft Account ({accountEmail})!", accountEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception polling Microsoft token");
            return (false, ex.Message, null);
        }
    }

    public async Task<(bool Success, string? Error)> DisconnectMicrosoftOAuthAsync()
    {
        try
        {
            var appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
            if (!File.Exists(appSettingsPath)) return (false, "appsettings.json not found.");

            var jsonText = await File.ReadAllTextAsync(appSettingsPath);
            var rootNode = JsonNode.Parse(jsonText) as JsonObject;
            if (rootNode == null) return (false, "Failed to parse appsettings.json.");

            var emailNode = rootNode["Email"] as JsonObject;
            if (emailNode != null)
            {
                emailNode["ActiveProvider"] = "SMTP";
                _config["Email:ActiveProvider"] = "SMTP";
                var msNode = emailNode["MicrosoftOAuth"] as JsonObject;
                if (msNode != null)
                {
                    msNode["IsConnected"] = false;
                    msNode["AccountEmail"] = "";
                    msNode["AccountName"] = "";
                    msNode["RefreshToken"] = "";
                    msNode["AccessToken"] = "";
                    msNode["TokenExpiresAt"] = null;
                    msNode["ConnectedAt"] = null;
                }
                _config["Email:MicrosoftOAuth:IsConnected"] = "false";
                _config["Email:MicrosoftOAuth:AccountEmail"] = "";
                _config["Email:MicrosoftOAuth:AccountName"] = "";
                _config["Email:MicrosoftOAuth:RefreshToken"] = "";
                _config["Email:MicrosoftOAuth:AccessToken"] = "";
            }

            var options = new JsonSerializerOptions { WriteIndented = true };
            await File.WriteAllTextAsync(appSettingsPath, rootNode.ToJsonString(options));
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to disconnect Microsoft OAuth");
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> SaveMicrosoftOAuthSettingsAsync(SaveMicrosoftOAuthSettingsRequest request)
    {
        try
        {
            var appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
            if (!File.Exists(appSettingsPath)) return (false, "appsettings.json not found.");

            var jsonText = await File.ReadAllTextAsync(appSettingsPath);
            var rootNode = JsonNode.Parse(jsonText) as JsonObject;
            if (rootNode == null) return (false, "Failed to parse appsettings.json.");

            var emailNode = rootNode["Email"] as JsonObject ?? new JsonObject();
            if (!string.IsNullOrWhiteSpace(request.ActiveDispatchMode))
            {
                emailNode["ActiveProvider"] = request.ActiveDispatchMode;
                _config["Email:ActiveProvider"] = request.ActiveDispatchMode;
            }

            var msNode = emailNode["MicrosoftOAuth"] as JsonObject ?? new JsonObject();
            if (!string.IsNullOrWhiteSpace(request.ClientId))
            {
                msNode["ClientId"] = request.ClientId.Trim();
                _config["Email:MicrosoftOAuth:ClientId"] = request.ClientId.Trim();
            }
            if (!string.IsNullOrWhiteSpace(request.TenantId))
            {
                msNode["TenantId"] = request.TenantId.Trim();
                _config["Email:MicrosoftOAuth:TenantId"] = request.TenantId.Trim();
            }
            if (request.ClientSecret != null)
            {
                msNode["ClientSecret"] = request.ClientSecret.Trim();
                _config["Email:MicrosoftOAuth:ClientSecret"] = request.ClientSecret.Trim();
            }

            emailNode["MicrosoftOAuth"] = msNode;
            rootNode["Email"] = emailNode;

            var options = new JsonSerializerOptions { WriteIndented = true };
            await File.WriteAllTextAsync(appSettingsPath, rootNode.ToJsonString(options));
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string? Message)> TestMicrosoftGraphSendAsync(string targetEmail, int userId = 0)
    {
        var email = string.IsNullOrWhiteSpace(targetEmail)
            ? (_config["Email:MicrosoftOAuth:AccountEmail"] ?? "sales@greenconcrete.sa")
            : targetEmail.Trim();

        var isMsConnected = string.Equals(_config["Email:MicrosoftOAuth:IsConnected"], "true", StringComparison.OrdinalIgnoreCase);
        if (!isMsConnected)
        {
            return (false, "Microsoft Account is not linked. Please click 'Sign in with Microsoft' to connect your account first.");
        }

        if (userId <= 0)
        {
            var fallbackId = await _db.AppUsers.AsNoTracking().Where(u => u.IsActive).Select(u => u.Id).FirstOrDefaultAsync();
            userId = fallbackId > 0 ? fallbackId : 1;
        }

        var senderEmail = _config["Email:MicrosoftOAuth:AccountEmail"] ?? "sales@greenconcrete.sa";
        var senderName = _config["Email:MicrosoftOAuth:AccountName"] ?? "Green Concrete Team";

        var testRequest = new SendEmailRequest(
            ToEmail: email,
            ToName: "CRM Administrator",
            Subject: "Green Concrete CRM — Microsoft Graph API Verification",
            HtmlBody: "<p>Congratulations! Your Microsoft Account is successfully linked to Green Concrete CRM via <strong>Microsoft Graph API</strong>.</p><p>Outgoing emails will now dispatch directly and securely without basic SMTP passwords.</p>"
        );

        var finalHtml = EmailFormatter.ToBrandedHtml(testRequest.HtmlBody, testRequest.Subject, senderName);

        var log = new EmailLog
        {
            SentByUserId = userId,
            FromEmail = senderEmail,
            FromName = senderName,
            ToEmail = email,
            ToName = "CRM Administrator",
            Subject = testRequest.Subject,
            HtmlBody = finalHtml,
            Status = "Sending",
            SentAt = DateTime.UtcNow
        };

        try
        {
            _db.EmailLogs.Add(log);
            await _db.SaveChangesAsync();
        }
        catch (Exception dbEx)
        {
            _logger.LogWarning(dbEx, "Could not save test email log to DB");
        }

        var (success, logDto, err) = await SendViaMicrosoftGraphAsync(testRequest, log, senderEmail, senderName, finalHtml, userId);
        if (success)
            return (true, $"Verification email successfully dispatched via Microsoft Graph API to {email}!");
        return (false, $"Microsoft Graph test failed: {err}");
    }

    private async Task SaveMicrosoftOAuthProfileAsync(
        string accountEmail, string accountName, string refreshToken, string accessToken, int expiresIn)
    {
        try
        {
            var appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
            if (!File.Exists(appSettingsPath)) return;

            var jsonText = await File.ReadAllTextAsync(appSettingsPath);
            var rootNode = JsonNode.Parse(jsonText) as JsonObject;
            if (rootNode == null) return;

            var emailNode = rootNode["Email"] as JsonObject ?? new JsonObject();
            emailNode["ActiveProvider"] = "MicrosoftOAuth";

            var msNode = emailNode["MicrosoftOAuth"] as JsonObject ?? new JsonObject();
            msNode["IsConnected"] = true;
            msNode["AccountEmail"] = accountEmail;
            msNode["AccountName"] = accountName;
            msNode["RefreshToken"] = refreshToken;
            msNode["AccessToken"] = accessToken;
            msNode["TokenExpiresAt"] = DateTime.UtcNow.AddSeconds(expiresIn).ToString("o");
            msNode["ConnectedAt"] = DateTime.UtcNow.ToString("o");

            emailNode["MicrosoftOAuth"] = msNode;
            rootNode["Email"] = emailNode;

            _config["Email:ActiveProvider"] = "MicrosoftOAuth";
            _config["Email:MicrosoftOAuth:IsConnected"] = "true";
            _config["Email:MicrosoftOAuth:AccountEmail"] = accountEmail;
            _config["Email:MicrosoftOAuth:AccountName"] = accountName;
            _config["Email:MicrosoftOAuth:RefreshToken"] = refreshToken;
            _config["Email:MicrosoftOAuth:AccessToken"] = accessToken;

            var options = new JsonSerializerOptions { WriteIndented = true };
            await File.WriteAllTextAsync(appSettingsPath, rootNode.ToJsonString(options));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist Microsoft OAuth profile to appsettings.json");
        }
    }

    private async Task SaveMicrosoftOAuthTokensAsync(string? accessToken, string? refreshToken, int expiresIn)
    {
        try
        {
            var appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
            if (!File.Exists(appSettingsPath)) return;

            var jsonText = await File.ReadAllTextAsync(appSettingsPath);
            var rootNode = JsonNode.Parse(jsonText) as JsonObject;
            if (rootNode == null) return;

            var emailNode = rootNode["Email"] as JsonObject;
            var msNode = emailNode?["MicrosoftOAuth"] as JsonObject;
            if (msNode != null)
            {
                if (!string.IsNullOrWhiteSpace(accessToken))
                    msNode["AccessToken"] = accessToken;
                if (!string.IsNullOrWhiteSpace(refreshToken))
                    msNode["RefreshToken"] = refreshToken;
                msNode["TokenExpiresAt"] = DateTime.UtcNow.AddSeconds(expiresIn).ToString("o");
            }

            var options = new JsonSerializerOptions { WriteIndented = true };
            await File.WriteAllTextAsync(appSettingsPath, rootNode.ToJsonString(options));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update refreshed Microsoft OAuth tokens in appsettings.json");
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static EmailLogDto MapToDto(EmailLog e) => new(
        e.Id, e.LeadId, e.ContactId, null, null,
        e.TemplateId, null, e.ToEmail, e.ToName,
        e.FromEmail, e.FromName,
        e.Subject, e.HtmlBody, e.Status, e.ErrorMessage, null, e.SentAt);
}
