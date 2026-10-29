namespace CRM.Data.Entities;

public class EmailLog
{
    public int Id { get; set; }
    public int? LeadId { get; set; }
    public int? ContactId { get; set; }
    public int? TemplateId { get; set; }
    public int SentByUserId { get; set; }

    public string? FromEmail { get; set; }
    public string? FromName { get; set; }
    public string ToEmail { get; set; } = string.Empty;
    public string? ToName { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string Status { get; set; } = "Sent";          // Sent, Failed, Bounced
    public string? ErrorMessage { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Lead? Lead { get; set; }
    public Contact? Contact { get; set; }
    public EmailTemplate? Template { get; set; }
    public AppUser? SentBy { get; set; }
}
