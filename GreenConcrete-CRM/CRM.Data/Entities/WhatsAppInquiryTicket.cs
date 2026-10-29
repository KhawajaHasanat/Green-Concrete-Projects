namespace CRM.Data.Entities;

public class WhatsAppInquiryTicket
{
    public int Id { get; set; }
    public int WhatsAppContactId { get; set; }
    public string CustomerPhone { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Department { get; set; } = "GeneralInquiry"; // OrderBooking, OperationSupport, Helpdesk, GeneralInquiry
    public string Status { get; set; } = "OpenQueue";          // OpenQueue, InProgress, Resolved
    public string? TicketNumber { get; set; }

    public int? AssignedAgentId { get; set; }
    public string? AssignedAgentName { get; set; }

    public string? LastInquiryMessage { get; set; }
    public DateTime LastInquiryAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClaimedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public AppUser? AssignedAgent { get; set; }
}
