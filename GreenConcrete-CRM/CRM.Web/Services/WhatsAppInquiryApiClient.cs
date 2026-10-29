using System.Net.Http.Json;
using CRM.Shared.DTOs;

namespace CRM.Web.Services;

public class WhatsAppInquiryApiClient
{
    private readonly HttpClient _http;
    private readonly ILogger<WhatsAppInquiryApiClient> _logger;

    public WhatsAppInquiryApiClient(IHttpClientFactory factory, ILogger<WhatsAppInquiryApiClient> logger)
    {
        _http = factory.CreateClient("CrmApi");
        _logger = logger;
    }

    public async Task<List<WhatsAppInquiryItemDto>> GetInquiriesAsync(
        string? department = null, 
        string? status = null, 
        int? agentId = null, 
        string? search = null)
    {
        try
        {
            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(department)) query.Add($"department={Uri.EscapeDataString(department)}");
            if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
            if (agentId.HasValue && agentId.Value > 0) query.Add($"agentId={agentId.Value}");
            if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");

            var url = "api/whatsapp/inquiries" + (query.Count > 0 ? "?" + string.Join("&", query) : "");
            var resp = await _http.GetFromJsonAsync<ApiResult<List<WhatsAppInquiryItemDto>>>(url);
            return resp?.Data ?? new List<WhatsAppInquiryItemDto>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load WhatsApp inquiries");
            return new List<WhatsAppInquiryItemDto>();
        }
    }

    public async Task<List<WhatsAppMessageItemDto>> GetChatHistoryAsync(int whatsAppContactId)
    {
        try
        {
            var url = $"api/whatsapp/inquiries/{whatsAppContactId}/chat-history";
            var resp = await _http.GetFromJsonAsync<ApiResult<List<WhatsAppMessageItemDto>>>(url);
            return resp?.Data ?? new List<WhatsAppMessageItemDto>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load chat history for ContactId {ContactId}", whatsAppContactId);
            return new List<WhatsAppMessageItemDto>();
        }
    }

    public async Task<bool> ClaimInquiryAsync(int ticketId, int? agentId = null, string? agentName = null)
    {
        try
        {
            var req = new ClaimInquiryRequest { TicketId = ticketId, AgentId = agentId, AgentName = agentName };
            var resp = await _http.PostAsJsonAsync("api/whatsapp/inquiries/claim", req);
            return resp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to claim inquiry {TicketId}", ticketId);
            return false;
        }
    }

    public async Task<bool> SendReplyAsync(
        int contactId, 
        string recipientPhone, 
        string messageText, 
        int? agentId = null, 
        string? agentName = null,
        string? mediaBase64 = null,
        string? mediaFileName = null,
        string? mediaMimeType = null,
        string? mediaType = null)
    {
        try
        {
            var req = new SendWhatsAppReplyRequest
            {
                WhatsAppContactId = contactId,
                RecipientPhone = recipientPhone,
                MessageText = messageText,
                AgentId = agentId,
                AgentName = agentName,
                MediaBase64 = mediaBase64,
                MediaFileName = mediaFileName,
                MediaMimeType = mediaMimeType,
                MediaType = mediaType
            };
            var resp = await _http.PostAsJsonAsync("api/whatsapp/inquiries/reply", req);
            return resp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp reply to {Phone}", recipientPhone);
            return false;
        }
    }

    public async Task<bool> ResolveInquiryAsync(int ticketId)
    {
        try
        {
            var resp = await _http.PostAsync($"api/whatsapp/inquiries/{ticketId}/resolve", null);
            return resp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to resolve inquiry {TicketId}", ticketId);
            return false;
        }
    }

    public async Task<WhatsAppDepartmentSummaryDto?> GetSummaryAsync()
    {
        try
        {
            var resp = await _http.GetFromJsonAsync<ApiResult<WhatsAppDepartmentSummaryDto>>("api/whatsapp/inquiries/summary");
            return resp?.Data;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load department summary");
            return null;
        }
    }
}
