using CRM.Shared.Enums;

namespace CRM.Data.Entities;

/// <summary>
/// Immutable append-only landing table for every inbound lead source.
/// Never overwritten — full audit of what came in before processing.
/// </summary>
public class RawLeadPayload
{
    public int Id { get; set; }
    public LeadSource Source { get; set; }
    public string? SourceDetail { get; set; }           // e.g. search query, portal name
    public string Payload { get; set; } = string.Empty; // raw JSON from source
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public string ProcessingStatus { get; set; } = "Pending"; // Pending / Processing / Done / Failed / Duplicate
    public DateTime? ProcessedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ExternalId { get; set; }             // ID from the source system (dedup key)
    public int? ResultLeadId { get; set; }              // set after processing

    // ── Navigation
    public Lead? ResultLead { get; set; }
}
