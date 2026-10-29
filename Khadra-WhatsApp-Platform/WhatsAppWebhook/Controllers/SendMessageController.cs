using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppWebhook.Data;
using WhatsAppWebhook.Models;
using WhatsAppWebhook.Services;

namespace WhatsAppWebhook.Controllers;

[ApiController]
[Route("send-message")]
public class SendMessageController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWhatsAppService _whatsApp;
    private readonly IConfiguration _config;
    private readonly ILogger<SendMessageController> _logger;

    public SendMessageController(
        AppDbContext db,
        IWhatsAppService whatsApp,
        IConfiguration config,
        ILogger<SendMessageController> logger)
    {
        _db = db;
        _whatsApp = whatsApp;
        _config = config;
        _logger = logger;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // POST /send-message
    // Body: { "to": "966501234567", "message": "Hello!" }
    // ══════════════════════════════════════════════════════════════════════════
    [HttpPost]
    public async Task<IActionResult> Send([FromBody] SendMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.To))
            return BadRequest(new { error = "Phone number (to) is required." });

        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { error = "Message body is required." });

        // Normalize phone number: strip +, spaces, dashes
        var normalizedTo = request.To.Replace("+", "").Replace(" ", "").Replace("-", "").Trim();

        _logger.LogInformation("📤 Sending message to {To} (normalized: {Normalized})", request.To, normalizedTo);

        // 1. Get or create contact (best-effort — don't fail if DB is unavailable)
        Contact? contact = null;
        bool dbAvailable = true;
        try
        {
            contact = await _db.Contacts
                .FirstOrDefaultAsync(c => c.PhoneNumber == normalizedTo);

            if (contact == null)
            {
                contact = new Contact
                {
                    PhoneNumber    = normalizedTo,
                    FirstContactAt = DateTime.UtcNow,
                    LastContactAt  = DateTime.UtcNow
                };
                _db.Contacts.Add(contact);
                await _db.SaveChangesAsync();
            }
        }
        catch (Exception dbEx)
        {
            dbAvailable = false;
            _logger.LogWarning(dbEx, "⚠️ DB unavailable — proceeding to send message without DB logging.");
        }

        // 2. Send via WhatsApp API (always attempt even if DB is down)
        var sent = await _whatsApp.SendTextMessageAsync(normalizedTo, request.Message);

        var myPhoneNumber = _config["WhatsApp:PhoneNumber"] ?? "Unknown";

        // 3. Save outgoing message to DB (best-effort)
        int? savedMessageId = null;
        if (dbAvailable && contact != null)
        {
            try
            {
                var message = new Message
                {
                    ContactId   = contact.Id,
                    FromNumber  = myPhoneNumber,
                    ToNumber    = normalizedTo,
                    Body        = request.Message,
                    MessageType = "text",
                    Direction   = "outgoing",
                    Status      = sent ? "sent" : "failed",
                    ReceivedAt  = DateTime.UtcNow,
                    SentAt      = sent ? DateTime.UtcNow : null
                };

                _db.Messages.Add(message);
                await _db.SaveChangesAsync();
                savedMessageId = message.Id;
            }
            catch (Exception dbEx)
            {
                _logger.LogWarning(dbEx, "⚠️ Could not save message to DB.");
            }
        }

        if (sent)
        {
            return Ok(new
            {
                success    = true,
                messageId  = savedMessageId,
                to         = normalizedTo,
                status     = "sent",
                sentAt     = DateTime.UtcNow,
                dbLogged   = dbAvailable && savedMessageId.HasValue
            });
        }

        return StatusCode(500, new
        {
            success   = false,
            error     = "Failed to send message via WhatsApp API. Check server logs for details.",
            messageId = savedMessageId
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // POST /send-message/bulk
    // Body: { "numbers": ["966501234567", "966509876543"], "message": "Hello!" }
    // Sends the same message to multiple numbers one by one with a small delay.
    // ══════════════════════════════════════════════════════════════════════════
    [HttpPost("bulk")]
    public async Task<IActionResult> SendBulk([FromBody] BulkSendRequest request)
    {
        if (request.Numbers == null || !request.Numbers.Any())
            return BadRequest(new { error = "At least one phone number is required." });

        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { error = "Message body is required." });

        _logger.LogInformation("📤 Bulk send to {Count} numbers", request.Numbers.Count());

        var results = await _whatsApp.SendBulkTextMessageAsync(request.Numbers, request.Message);

        var successCount = results.Count(r => r.Success);
        var failCount    = results.Count(r => !r.Success);

        return Ok(new
        {
            summary = new
            {
                total   = results.Count,
                sent    = successCount,
                failed  = failCount,
                sentAt  = DateTime.UtcNow
            },
            results = results.Select(r => new
            {
                r.PhoneNumber,
                r.Success,
                r.MessageId,
                r.Error
            })
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // POST /send-message/template
    // Body: { "to": "966501234567", "templateName": "hello_world", "languageCode": "en_US", "params": [] }
    // Sends a Meta-approved template to a single number.
    // ══════════════════════════════════════════════════════════════════════════
    [HttpPost("template")]
    public async Task<IActionResult> SendTemplate([FromBody] TemplateSendRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.To))
            return BadRequest(new { error = "Phone number (to) is required." });
        if (string.IsNullOrWhiteSpace(request.TemplateName))
            return BadRequest(new { error = "templateName is required." });

        var normalized = request.To.Replace("+", "").Replace(" ", "").Replace("-", "").Trim();
        var lang       = string.IsNullOrWhiteSpace(request.LanguageCode) ? "en_US" : request.LanguageCode;

        _logger.LogInformation("📤 Sending template '{T}' to {Phone}", request.TemplateName, normalized);

        bool sent = request.Params != null && request.Params.Count > 0
            ? await _whatsApp.SendTemplateWithParamsAsync(normalized, request.TemplateName, lang, request.Params)
            : await _whatsApp.SendTemplateMessageAsync(normalized, request.TemplateName, lang);

        if (sent)
            return Ok(new { success = true, to = normalized, template = request.TemplateName, sentAt = DateTime.UtcNow });

        return StatusCode(500, new { success = false, error = "Template send failed. Check logs." });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // POST /send-message/template/bulk
    // Body: { "numbers": ["966501234567", ...], "templateName": "hello_world", "languageCode": "en_US", "params": [] }
    // Sends a Meta-approved template to multiple numbers.
    // ══════════════════════════════════════════════════════════════════════════
    [HttpPost("template/bulk")]
    public async Task<IActionResult> SendTemplateBulk([FromBody] BulkTemplateSendRequest request)
    {
        if (request.Numbers == null || !request.Numbers.Any())
            return BadRequest(new { error = "At least one phone number is required." });
        if (string.IsNullOrWhiteSpace(request.TemplateName))
            return BadRequest(new { error = "templateName is required." });

        var lang = string.IsNullOrWhiteSpace(request.LanguageCode) ? "en_US" : request.LanguageCode;

        _logger.LogInformation("📤 Bulk template '{T}' to {Count} numbers", request.TemplateName, request.Numbers.Count());

        var results = await _whatsApp.SendBulkTemplateAsync(
            request.Numbers, request.TemplateName, lang, request.Params);

        return Ok(new
        {
            summary = new
            {
                total    = results.Count,
                sent     = results.Count(r => r.Success),
                failed   = results.Count(r => !r.Success),
                template = request.TemplateName,
                sentAt   = DateTime.UtcNow
            },
            results = results.Select(r => new { r.PhoneNumber, r.Success, r.MessageId, r.Error })
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // GET /send-message/history/{phoneNumber}
    // Returns full message history for a contact
    // ══════════════════════════════════════════════════════════════════════════
    [HttpGet("history/{phoneNumber}")]
    public async Task<IActionResult> GetHistory(string phoneNumber)
    {
        var contact = await _db.Contacts
            .Include(c => c.Messages.OrderByDescending(m => m.ReceivedAt))
            .FirstOrDefaultAsync(c => c.PhoneNumber == phoneNumber);

        if (contact == null)
            return NotFound(new { error = $"No contact found for {phoneNumber}" });

        return Ok(new
        {
            contact = new
            {
                contact.Id,
                contact.PhoneNumber,
                contact.Name,
                contact.FirstContactAt,
                contact.LastContactAt
            },
            messages = contact.Messages.Select(m => new
            {
                m.Id,
                m.Direction,
                m.Body,
                m.MessageType,
                m.Status,
                m.ReceivedAt,
                m.SentAt
            })
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // GET /send-message/contacts
    // Returns all contacts
    // ══════════════════════════════════════════════════════════════════════════
    [HttpGet("contacts")]
    public async Task<IActionResult> GetContacts()
    {
        var contacts = await _db.Contacts
            .OrderByDescending(c => c.LastContactAt)
            .Select(c => new
            {
                c.Id,
                c.PhoneNumber,
                c.Name,
                c.WhatsAppId,
                c.FirstContactAt,
                c.LastContactAt,
                MessageCount = c.Messages.Count
            })
            .ToListAsync();

        return Ok(contacts);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // GET /send-message/error-logs
    // Returns the latest critical error logs for payment, token, and delivery issues
    // ══════════════════════════════════════════════════════════════════════════
    [HttpGet("error-logs")]
    public async Task<IActionResult> GetErrorLogs([FromQuery] int lines = 50)
    {
        var logFile = System.IO.Path.Combine(AppContext.BaseDirectory, "error_log.txt");
        if (!System.IO.File.Exists(logFile))
            return Ok(new { message = "No errors recorded yet. System is clean." });

        var allLines = await System.IO.File.ReadAllLinesAsync(logFile);
        var recentLines = allLines.TakeLast(lines);
        return Content(string.Join("\n", recentLines), "text/plain");
    }
}
