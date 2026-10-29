namespace CRM.Data.Entities;

public class EmailTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string Category { get; set; } = "General";        // e.g. LeadGeneration, FollowUp, Quotation, Introduction
    public string? PlaceholderHints { get; set; }             // JSON list of {{placeholders}} in the template
    public bool IsActive { get; set; } = true;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public AppUser? CreatedBy { get; set; }
    public ICollection<EmailLog> EmailLogs { get; set; } = [];
}
