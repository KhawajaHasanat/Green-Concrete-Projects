using System.Net.Http.Json;
using CRM.Shared.DTOs;

namespace CRM.Web.Services;

// ── Email DTOs (mirror API) ─────────────────────────────────────────────────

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

public record SmtpSettingsDto(
    string SmtpHost,
    int SmtpPort,
    string SmtpUser,
    string SmtpPassword,
    string SenderEmail,
    string SenderName,
    bool EnableSsl);

// ── Frontend Service ────────────────────────────────────────────────────────

public class EmailApiService
{
    private readonly ApiClient _api;
    public EmailApiService(ApiClient api) => _api = api;

    /// <summary>Send an email via the API.</summary>
    public async Task<(bool Success, EmailLogDto? Log, string? Error)> SendEmailAsync(SendEmailRequest request)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/send", request);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult<EmailLogDto>>();

            if (result?.Success == true && result.Data != null)
                return (true, result.Data, null);

            return (false, null, result?.Message ?? "Unknown error");
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    /// <summary>Get email sending history.</summary>
    public async Task<List<EmailLogDto>> GetLogsAsync(
        int? leadId = null,
        int? contactId = null,
        string? search = null,
        string? status = null,
        int pageSize = 100)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var q = $"api/email/logs?pageSize={pageSize}";
            if (leadId.HasValue) q += $"&leadId={leadId}";
            if (contactId.HasValue) q += $"&contactId={contactId}";
            if (!string.IsNullOrWhiteSpace(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrWhiteSpace(status)) q += $"&status={Uri.EscapeDataString(status)}";

            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<List<EmailLogDto>>>(q);
            return resp?.Data ?? [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Get all active email templates.</summary>
    public async Task<List<EmailTemplateDto>> GetTemplatesAsync(string? category = null)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var q = "api/email/templates?activeOnly=true";
            if (!string.IsNullOrWhiteSpace(category)) q += $"&category={Uri.EscapeDataString(category)}";

            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<List<EmailTemplateDto>>>(q);
            return resp?.Data ?? [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Create a new email template.</summary>
    public async Task<(bool Success, EmailTemplateDto? Template, string? Error)> CreateTemplateAsync(CreateEmailTemplateRequest request)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/templates", request);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult<EmailTemplateDto>>();

            if (result?.Success == true && result.Data != null)
                return (true, result.Data, null);

            return (false, null, result?.Message ?? "Unknown error");
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    /// <summary>Delete a template.</summary>
    public async Task<bool> DeleteTemplateAsync(int id)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().DeleteAsync($"api/email/templates/{id}");
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Get SMTP Settings.</summary>
    public async Task<SmtpSettingsDto?> GetSmtpSettingsAsync()
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<SmtpSettingsDto>>("api/email/settings");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Save SMTP Settings.</summary>
    public async Task<(bool Success, string? Error)> SaveSmtpSettingsAsync(SmtpSettingsDto settings)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/settings", settings);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult>();
            if (result?.Success == true) return (true, null);
            return (false, result?.Message ?? "Failed to save settings");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Test SMTP connection.</summary>
    public async Task<(bool Success, string? Message)> TestSmtpConnectionAsync(SmtpSettingsDto settings)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/test-connection", settings);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult>();
            if (result?.Success == true) return (true, result.Message ?? "Connection successful!");
            return (false, result?.Message ?? "Connection failed");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Get current Microsoft OAuth status.</summary>
    public async Task<MicrosoftOAuthStatusDto?> GetMicrosoftOAuthStatusAsync()
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<MicrosoftOAuthStatusDto>>("api/email/oauth/microsoft-status");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Start Microsoft Device Code flow.</summary>
    public async Task<MicrosoftDeviceCodeResponse?> StartMicrosoftDeviceCodeAsync()
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsync("api/email/oauth/microsoft-start-device-code", null);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult<MicrosoftDeviceCodeResponse>>();
            return result?.Data;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Poll Microsoft for authentication completion.</summary>
    public async Task<(bool Success, string Message)> PollMicrosoftDeviceCodeAsync(string deviceCode)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/oauth/microsoft-poll-device-code", new { deviceCode });
            var result = await resp.Content.ReadFromJsonAsync<ApiResult>();
            if (result?.Success == true) return (true, result.Message ?? "Successfully connected to Microsoft!");
            return (false, result?.Message ?? "Authorization pending");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Disconnect Microsoft account.</summary>
    public async Task<(bool Success, string? Error)> DisconnectMicrosoftOAuthAsync()
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsync("api/email/oauth/microsoft-disconnect", null);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult>();
            if (result?.Success == true) return (true, null);
            return (false, result?.Message ?? "Failed to disconnect.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Send test ping via Microsoft Graph API.</summary>
    public async Task<(bool Success, string Message)> TestMicrosoftGraphSendAsync(string? targetEmail = null)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/oauth/microsoft-test-send", new { targetEmail });
            var result = await resp.Content.ReadFromJsonAsync<ApiResult>();
            if (result?.Success == true) return (true, result.Message ?? "Microsoft Graph ping successful!");
            return (false, result?.Message ?? "Microsoft Graph ping failed.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Save Microsoft OAuth settings.</summary>
    public async Task<(bool Success, string? Error)> SaveMicrosoftOAuthSettingsAsync(SaveMicrosoftOAuthSettingsRequest request)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().PostAsJsonAsync("api/email/oauth/microsoft-save-settings", request);
            var result = await resp.Content.ReadFromJsonAsync<ApiResult>();
            if (result?.Success == true) return (true, null);
            return (false, result?.Message ?? "Failed to save settings.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
