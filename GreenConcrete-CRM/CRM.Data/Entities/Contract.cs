namespace CRM.Data.Entities;

public class Contract
{
    public int Id { get; set; }
    public int QuotationId { get; set; }
    public string Number { get; set; } = string.Empty;     // e.g. CT-2026-0001
    public DateTime SignedDate { get; set; }
    public decimal Value { get; set; }
    public string Status { get; set; } = "Active";         // Active / Completed / Terminated
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Quotation Quotation { get; set; } = null!;
    public ICollection<SalesOrder> SalesOrders { get; set; } = [];
}
