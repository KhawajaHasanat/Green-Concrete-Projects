using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/email")]
[Authorize]
public class EmailController : ControllerBase
{
    private readonly IEmailService _email;
    private readonly ILogger<EmailController> _logger;

    public EmailController(IEmailService email, ILogger<EmailController> logger)
    {
        _email = email;
        _logger = logger;
    }

    // ── Send Email ──────────────────────────────────────────────────────────

    /// <summary>Send an email to a lead/contact.</summary>
    [HttpPost("send")]
    public async Task<ActionResult<ApiResult<EmailLogDto>>> SendEmail([FromBody] SendEmailRequest request)
    {
        var userId = GetCurrentUserId();
        var (success, log, error) = await _email.SendEmailAsync(request, userId);

        if (!success)
            return BadRequest(ApiResult<EmailLogDto>.Fail(error ?? "Failed to send email."));

        return Ok(ApiResult<EmailLogDto>.Ok(log!));
    }

    // ── Email History ───────────────────────────────────────────────────────

    /// <summary>Get email sending history.</summary>
    [HttpGet("logs")]
    public async Task<ActionResult<ApiResult<List<EmailLogDto>>>> GetLogs(
        [FromQuery] int? leadId,
        [FromQuery] int? contactId,
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int pageSize = 100)
    {
        var logs = await _email.GetEmailLogsAsync(leadId, contactId, search, status, pageSize);
        return Ok(ApiResult<List<EmailLogDto>>.Ok(logs));
    }

    // ── Templates CRUD ──────────────────────────────────────────────────────

    /// <summary>List all email templates.</summary>
    [HttpGet("templates")]
    public async Task<ActionResult<ApiResult<List<EmailTemplateDto>>>> GetTemplates(
        [FromQuery] string? category,
        [FromQuery] bool activeOnly = true)
    {
        var templates = await _email.GetTemplatesAsync(category, activeOnly);
        return Ok(ApiResult<List<EmailTemplateDto>>.Ok(templates));
    }

    /// <summary>Get a single template by ID.</summary>
    [HttpGet("templates/{id:int}")]
    public async Task<ActionResult<ApiResult<EmailTemplateDto>>> GetTemplate(int id)
    {
        var template = await _email.GetTemplateByIdAsync(id);
        if (template is null)
            return NotFound(ApiResult.Fail($"Template {id} not found."));
        return Ok(ApiResult<EmailTemplateDto>.Ok(template));
    }

    /// <summary>Create a new email template.</summary>
    [HttpPost("templates")]
    public async Task<ActionResult<ApiResult<EmailTemplateDto>>> CreateTemplate([FromBody] CreateEmailTemplateRequest request)
    {
        var userId = GetCurrentUserId();
        var template = await _email.CreateTemplateAsync(request, userId);
        return CreatedAtAction(nameof(GetTemplate), new { id = template.Id }, ApiResult<EmailTemplateDto>.Ok(template));
    }

    /// <summary>Update an existing template.</summary>
    [HttpPut("templates/{id:int}")]
    public async Task<ActionResult<ApiResult<EmailTemplateDto>>> UpdateTemplate(int id, [FromBody] UpdateEmailTemplateRequest request)
    {
        var template = await _email.UpdateTemplateAsync(id, request);
        if (template is null)
            return NotFound(ApiResult.Fail($"Template {id} not found."));
        return Ok(ApiResult<EmailTemplateDto>.Ok(template));
    }

    /// <summary>Delete a template.</summary>
    [HttpDelete("templates/{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<ApiResult>> DeleteTemplate(int id)
    {
        var deleted = await _email.DeleteTemplateAsync(id);
        if (!deleted)
            return NotFound(ApiResult.Fail($"Template {id} not found."));
        return Ok(ApiResult.Ok("Template deleted."));
    }

    // ── SMTP Server Configuration ───────────────────────────────────────────

    /// <summary>Get current SMTP configuration settings.</summary>
    [HttpGet("settings")]
    [Authorize]
    public async Task<ActionResult<ApiResult<SmtpSettingsDto>>> GetSettings()
    {
        var settings = await _email.GetSmtpSettingsAsync();
        return Ok(ApiResult<SmtpSettingsDto>.Ok(settings));
    }

    /// <summary>Update SMTP configuration settings.</summary>
    [HttpPost("settings")]
    [Authorize]
    public async Task<ActionResult<ApiResult>> SaveSettings([FromBody] SmtpSettingsDto settings)
    {
        var (success, error) = await _email.SaveSmtpSettingsAsync(settings);
        if (!success)
            return BadRequest(ApiResult.Fail(error ?? "Failed to save settings."));
        return Ok(ApiResult.Ok("Settings saved successfully."));
    }

    /// <summary>Test SMTP connection with given settings.</summary>
    [HttpPost("test-connection")]
    [Authorize]
    public async Task<ActionResult<ApiResult>> TestConnection([FromBody] SmtpSettingsDto settings)
    {
        var (success, message) = await _email.TestSmtpConnectionAsync(settings);
        if (!success)
            return BadRequest(ApiResult.Fail(message ?? "Connection test failed."));
        return Ok(ApiResult.Ok(message ?? "Connection successful."));
    }

    // ── Microsoft Modern Auth & Graph API Endpoints ─────────────────────────

    /// <summary>Get current Microsoft OAuth connection status.</summary>
    [HttpGet("oauth/microsoft-status")]
    [Authorize]
    public async Task<ActionResult<ApiResult<MicrosoftOAuthStatusDto>>> GetMicrosoftOAuthStatus()
    {
        var status = await _email.GetMicrosoftOAuthStatusAsync();
        return Ok(ApiResult<MicrosoftOAuthStatusDto>.Ok(status));
    }

    /// <summary>Initiate Microsoft Device Code authorization flow.</summary>
    [HttpPost("oauth/microsoft-start-device-code")]
    [Authorize]
    public async Task<ActionResult<ApiResult<MicrosoftDeviceCodeResponse>>> StartMicrosoftDeviceCode()
    {
        var response = await _email.StartMicrosoftDeviceCodeAsync();
        if (response == null)
            return BadRequest(ApiResult.Fail("Failed to initiate Microsoft sign-in. Please verify your connection."));
        return Ok(ApiResult<MicrosoftDeviceCodeResponse>.Ok(response));
    }

    /// <summary>Poll Microsoft for authentication completion with device code.</summary>
    [HttpPost("oauth/microsoft-poll-device-code")]
    [Authorize]
    public async Task<ActionResult<ApiResult>> PollMicrosoftDeviceCode([FromBody] JsonElement body)
    {
        var code = body.TryGetProperty("deviceCode", out var c) ? c.GetString() ?? "" : "";
        if (string.IsNullOrWhiteSpace(code))
            return BadRequest(ApiResult.Fail("Device code is required."));

        var (success, message, accountEmail) = await _email.PollMicrosoftDeviceCodeTokenAsync(code);
        if (!success)
            return Ok(ApiResult.Fail(message));
        return Ok(ApiResult.Ok(message));
    }

    /// <summary>Disconnect linked Microsoft account.</summary>
    [HttpPost("oauth/microsoft-disconnect")]
    [Authorize]
    public async Task<ActionResult<ApiResult>> DisconnectMicrosoftOAuth()
    {
        var (success, error) = await _email.DisconnectMicrosoftOAuthAsync();
        if (!success)
            return BadRequest(ApiResult.Fail(error ?? "Failed to disconnect Microsoft account."));
        return Ok(ApiResult.Ok("Microsoft account disconnected successfully."));
    }

    /// <summary>Send test email verification ping via Microsoft Graph API.</summary>
    [HttpPost("oauth/microsoft-test-send")]
    [Authorize]
    public async Task<ActionResult<ApiResult>> TestMicrosoftGraphSend([FromBody] JsonElement body)
    {
        var targetEmail = body.TryGetProperty("targetEmail", out var t) ? t.GetString() : null;
        var userId = GetCurrentUserId();
        var (success, message) = await _email.TestMicrosoftGraphSendAsync(targetEmail ?? "", userId);
        if (!success)
            return BadRequest(ApiResult.Fail(message ?? "Microsoft Graph test send failed."));
        return Ok(ApiResult.Ok(message));
    }

    /// <summary>Update Microsoft OAuth configuration settings.</summary>
    [HttpPost("oauth/microsoft-save-settings")]
    [Authorize]
    public async Task<ActionResult<ApiResult>> SaveMicrosoftOAuthSettings([FromBody] SaveMicrosoftOAuthSettingsRequest request)
    {
        var (success, error) = await _email.SaveMicrosoftOAuthSettingsAsync(request);
        if (!success)
            return BadRequest(ApiResult.Fail(error ?? "Failed to save Microsoft settings."));
        return Ok(ApiResult.Ok("Microsoft settings saved successfully."));
    }

    private int GetCurrentUserId()
    {
        var claim = User.FindFirst("userId")?.Value 
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value 
            ?? User.FindFirst("sub")?.Value 
            ?? "0";
        return int.TryParse(claim, out var id) ? id : 0;
    }
}
