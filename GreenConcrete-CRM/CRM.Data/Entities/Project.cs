using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class Project
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ProjectType Type { get; set; } = ProjectType.Commercial;
    public ProjectStage Stage { get; set; } = ProjectStage.Planning;
    public decimal? EstimatedValue { get; set; }    // SAR
    public decimal? EstimatedVolume { get; set; }   // m³ of ready-mix needed
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? SiteRegion { get; set; }
    public string? SiteAddress { get; set; }
    public string? Country { get; set; }
    public double? SiteLatitude { get; set; }
    public double? SiteLongitude { get; set; }
    public string? TenderNumber { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Company Company { get; set; } = null!;
    public ICollection<Lead> Leads { get; set; } = [];
    public ICollection<Document> Documents { get; set; } = [];
}
