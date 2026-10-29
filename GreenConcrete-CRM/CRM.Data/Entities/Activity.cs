using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class Activity
{
    public int Id { get; set; }
    public int LeadId { get; set; }
    public int? AssignedToId { get; set; }
    public ActivityType Type { get; set; } = ActivityType.Note;
    public string Subject { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? CompletedDate { get; set; }
    public bool IsCompleted { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Lead Lead { get; set; } = null!;
    public AppUser? AssignedTo { get; set; }
}
