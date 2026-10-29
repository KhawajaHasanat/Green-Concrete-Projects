namespace CRM.Api.Services;

using CRM.Shared.DTOs;

public interface IWhatsAppInquiryService
{
    Task<List<WhatsAppInquiryItemDto>> GetInquiriesAsync(string? department = null, string? status = null, int? agentId = null, string? search = null);
    Task<List<WhatsAppMessageItemDto>> GetChatHistoryAsync(int whatsAppContactId);
    Task<bool> ClaimInquiryAsync(ClaimInquiryRequest request);
    Task<bool> SendReplyAsync(SendWhatsAppReplyRequest request);
    Task<bool> ResolveInquiryAsync(int ticketId);
    Task<WhatsAppDepartmentSummaryDto> GetDepartmentSummaryAsync();
    Task SyncInquiriesFromWhatsAppDbAsync();
    Task<WhatsAppMediaResult?> GetMessageMediaAsync(int messageId);
}
