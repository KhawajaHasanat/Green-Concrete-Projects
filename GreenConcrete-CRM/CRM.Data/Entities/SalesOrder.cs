namespace CRM.Data.Entities;

public class SalesOrder
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public string Number { get; set; } = string.Empty;     // e.g. SO-2026-0001
    public DateTime OrderDate { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveryDate { get; set; }
    public decimal Volume { get; set; }                    // m³ ready-mix
    public string? DeliveryAddress { get; set; }
    public double? DeliveryLatitude { get; set; }
    public double? DeliveryLongitude { get; set; }
    public string Status { get; set; } = "Pending";        // Pending / Confirmed / InTransit / Delivered / Cancelled
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Contract Contract { get; set; } = null!;
}
