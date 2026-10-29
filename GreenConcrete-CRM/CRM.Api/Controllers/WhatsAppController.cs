using CRM.Api.Services;
using CRM.Data;
using CRM.Shared.DTOs;
using CRM.Shared.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/whatsapp")]
public class WhatsAppController : ControllerBase
{
    private readonly CrmDbContext _db;
    private readonly IWhatsAppInquiryService _inquiryService;
    private readonly ILogger<WhatsAppController> _logger;

    public WhatsAppController(
        CrmDbContext db, 
        IWhatsAppInquiryService inquiryService,
        ILogger<WhatsAppController> logger)
    {
        _db = db;
        _inquiryService = inquiryService;
        _logger = logger;
    }

    /// <summary>
    /// Validates a phone number for WhatsApp compatibility (Mobile vs Landline, E.164 normalization, GCC region detection).
    /// If contactId is provided, caches the validation result in the database.
    /// </summary>
    [HttpGet("validate")]
    [AllowAnonymous]
    public async Task<IActionResult> ValidatePhone([FromQuery] string? phone, [FromQuery] string? country = null, [FromQuery] int? contactId = null)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return BadRequest(ApiResult<WhatsAppValidationResult>.Fail("Phone parameter is required."));
        }

        var result = WhatsAppValidator.Validate(phone, country);

        // Database Caching (Option 3): Remember verified or rejected status in DB
        if (contactId.HasValue && contactId.Value > 0)
        {
            try
            {
                var contact = await _db.Contacts.FirstOrDefaultAsync(c => c.Id == contactId.Value);
                if (contact != null)
                {
                    contact.WhatsAppNumber = result.IsOnWhatsApp ? result.CleanNumber : "NOT_ON_WHATSAPP";
                    contact.UpdatedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to cache WhatsApp status in DB for contact {ContactId}", contactId);
            }
        }

        return Ok(ApiResult<WhatsAppValidationResult>.Ok(result));
    }

    /// <summary>
    /// Retrieves support inquiries synced from WhatsAppDb, filterable by department, status, and search query.
    /// </summary>
    [HttpGet("inquiries")]
    [AllowAnonymous]
    public async Task<IActionResult> GetInquiries(
        [FromQuery] string? department = null,
        [FromQuery] string? status = null,
        [FromQuery] int? agentId = null,
        [FromQuery] string? search = null)
    {
        var inquiries = await _inquiryService.GetInquiriesAsync(department, status, agentId, search);
        return Ok(ApiResult<List<WhatsAppInquiryItemDto>>.Ok(inquiries));
    }

    /// <summary>
    /// Retrieves full message history for a specific WhatsApp contact.
    /// </summary>
    [HttpGet("inquiries/{contactId:int}/chat-history")]
    [AllowAnonymous]
    public async Task<IActionResult> GetChatHistory([FromRoute] int contactId)
    {
        var messages = await _inquiryService.GetChatHistoryAsync(contactId);
        return Ok(ApiResult<List<WhatsAppMessageItemDto>>.Ok(messages));
    }

    /// <summary>
    /// Claims an open inquiry ticket and assigns it to an agent.
    /// </summary>
    [HttpPost("inquiries/claim")]
    [AllowAnonymous]
    public async Task<IActionResult> ClaimInquiry([FromBody] ClaimInquiryRequest request)
    {
        var success = await _inquiryService.ClaimInquiryAsync(request);
        return success 
            ? Ok(ApiResult<bool>.Ok(true, "Inquiry claimed successfully."))
            : BadRequest(ApiResult<bool>.Fail("Failed to claim inquiry."));
    }

    /// <summary>
    /// Sends an outbound reply via Meta Cloud API and logs the message in WhatsAppDb.
    /// </summary>
    [HttpPost("inquiries/reply")]
    [AllowAnonymous]
    public async Task<IActionResult> SendReply([FromBody] SendWhatsAppReplyRequest request)
    {
        var success = await _inquiryService.SendReplyAsync(request);
        return success
            ? Ok(ApiResult<bool>.Ok(true, "Reply dispatched."))
            : BadRequest(ApiResult<bool>.Fail("Failed to dispatch WhatsApp reply."));
    }

    /// <summary>
    /// Resolves an inquiry ticket.
    /// </summary>
    [HttpPost("inquiries/{ticketId:int}/resolve")]
    [AllowAnonymous]
    public async Task<IActionResult> ResolveInquiry([FromRoute] int ticketId)
    {
        var success = await _inquiryService.ResolveInquiryAsync(ticketId);
        return success
            ? Ok(ApiResult<bool>.Ok(true, "Inquiry marked as resolved."))
            : BadRequest(ApiResult<bool>.Fail("Failed to resolve inquiry."));
    }

    /// <summary>
    /// Returns counts of open inquiries by department.
    /// </summary>
    [HttpGet("inquiries/summary")]
    [AllowAnonymous]
    public async Task<IActionResult> GetDepartmentSummary()
    {
        var summary = await _inquiryService.GetDepartmentSummaryAsync();
        return Ok(ApiResult<WhatsAppDepartmentSummaryDto>.Ok(summary));
    }

    /// <summary>
    /// Streams or proxies WhatsApp media (voice notes, images, PDF documents) by MessageId.
    /// </summary>
    [HttpGet("media/{messageId:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMedia([FromRoute] int messageId)
    {
        var media = await _inquiryService.GetMessageMediaAsync(messageId);
        if (media == null || media.Bytes == null || media.Bytes.Length == 0)
        {
            return NotFound();
        }
        return File(media.Bytes, media.ContentType, media.FileName);
    }
}
