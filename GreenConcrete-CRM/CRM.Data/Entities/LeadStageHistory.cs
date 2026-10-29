using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class LeadStageHistory
{
    public int Id { get; set; }
    public int LeadId { get; set; }
    public LeadStage? FromStage { get; set; }   // null on first insert
    public LeadStage ToStage { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public int? ChangedByUserId { get; set; }
    public string? Notes { get; set; }
    public string Trigger { get; set; } = "Manual"; // Manual / Pipeline / Hangfire / Webhook

    // ── Navigation
    public Lead Lead { get; set; } = null!;
}
