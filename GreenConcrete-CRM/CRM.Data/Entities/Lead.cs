using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class Lead
{
    public int Id { get; set; }
    public int? CompanyId { get; set; }
    public int? ContactId { get; set; }
    public int? ProjectId { get; set; }
    public int? AssignedToId { get; set; }      // FK → AppUser
    public int? RawLeadPayloadId { get; set; }  // lineage back to raw

    public LeadSource Source { get; set; } = LeadSource.Manual;
    public string? SourceDetail { get; set; }   // e.g. portal name, search keyword
    public LeadStage Stage { get; set; } = LeadStage.New;
    public int Score { get; set; } = 0;         // 0-100 rules-based initially
    public string? Notes { get; set; }

    // ── Timing
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastActivityAt { get; set; }
    public DateTime? SlaDeadline { get; set; }   // populated by workflow engine
    public bool IsEscalated { get; set; } = false;

    // ── Navigation
    public Company? Company { get; set; }
    public Contact? Contact { get; set; }
    public Project? Project { get; set; }
    public AppUser? AssignedTo { get; set; }
    public RawLeadPayload? RawLeadPayload { get; set; }
    public ICollection<LeadStageHistory> StageHistory { get; set; } = [];
    public ICollection<Activity> Activities { get; set; } = [];
    public ICollection<Opportunity> Opportunities { get; set; } = [];
    public ICollection<Document> Documents { get; set; } = [];
}
