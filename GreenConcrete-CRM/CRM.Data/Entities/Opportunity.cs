namespace CRM.Data.Entities;

public class Opportunity
{
    public int Id { get; set; }
    public int LeadId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal? Value { get; set; }             // SAR
    public decimal? EstimatedVolume { get; set; }   // m³
    public string Stage { get; set; } = "Open";     // Open / Proposal / Negotiation / Won / Lost
    public DateTime? CloseDate { get; set; }
    public decimal? Probability { get; set; }       // 0-100 %
    public string? LostReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Lead Lead { get; set; } = null!;
    public ICollection<Quotation> Quotations { get; set; } = [];
}
