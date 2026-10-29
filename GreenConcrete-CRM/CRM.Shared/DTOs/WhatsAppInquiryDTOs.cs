namespace CRM.Shared.DTOs;

public class WhatsAppInquiryItemDto
{
    public int TicketId { get; set; }
    public int WhatsAppContactId { get; set; }
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string Department { get; set; } = "GeneralInquiry";
    public string Status { get; set; } = "OpenQueue";
    public int? AssignedAgentId { get; set; }
    public string? AssignedAgentName { get; set; }
    public string? LastMessageText { get; set; }
    public DateTime LastMessageTime { get; set; }
    public string? TicketNumber { get; set; }
    public int UnreadCount { get; set; }
}

public class WhatsAppMessageItemDto
{
    public int Id { get; set; }
    public string Direction { get; set; } = "incoming"; // incoming, outgoing
    public string? FromNumber { get; set; }
    public string? ToNumber { get; set; }
    public string Body { get; set; } = string.Empty;
    public string MessageType { get; set; } = "text";
    public DateTime Timestamp { get; set; }
    public string Status { get; set; } = "sent";
}

public class SendWhatsAppReplyRequest
{
    public int WhatsAppContactId { get; set; }
    public string RecipientPhone { get; set; } = string.Empty;
    public string MessageText { get; set; } = string.Empty;
    public int? AgentId { get; set; }
    public string? AgentName { get; set; }
    public string? MediaBase64 { get; set; }
    public string? MediaFileName { get; set; }
    public string? MediaMimeType { get; set; }
    public string? MediaType { get; set; } // "document", "image"
}

public class ClaimInquiryRequest
{
    public int TicketId { get; set; }
    public int? AgentId { get; set; }
    public string? AgentName { get; set; }
}

public class ResolveInquiryRequest
{
    public int TicketId { get; set; }
}

public class WhatsAppDepartmentSummaryDto
{
    public int TotalOpen { get; set; }
    public int OrderBookingCount { get; set; }
    public int OperationSupportCount { get; set; }
    public int HelpdeskCount { get; set; }
    public int GeneralCount { get; set; }
}

public class WhatsAppMediaResult
{
    public byte[] Bytes { get; set; } = Array.Empty<byte>();
    public string ContentType { get; set; } = "application/octet-stream";
    public string? FileName { get; set; }
}
