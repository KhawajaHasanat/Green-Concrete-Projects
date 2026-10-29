namespace CRM.Data.Entities;

public class Quotation
{
    public int Id { get; set; }
    public int OpportunityId { get; set; }
    public string Number { get; set; } = string.Empty;     // e.g. QT-2026-0001
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public DateTime? ValidUntil { get; set; }
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = "Draft";          // Draft / Sent / Accepted / Rejected / Expired
    public string? Notes { get; set; }
    public int? SentByUserId { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? FollowUpAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Opportunity Opportunity { get; set; } = null!;
    public ICollection<Contract> Contracts { get; set; } = [];
}
