using System;
using System.Collections.Generic;

namespace MeedScraper.Models;

public class MeedProjectRecord
{
    public int Id { get; set; }
    public long MeedProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string? MeedUrl { get; set; }
    public string? Country { get; set; }
    public string? CityTown { get; set; }
    public string? LocationData { get; set; }
    public string? Industry { get; set; }
    public string? Sector { get; set; }
    public string? SubSector { get; set; }
    public string? ProfileType { get; set; }
    public string? ContractType { get; set; }
    public string? FacilityType { get; set; }
    public string? TerrainType { get; set; }
    public string? Stage { get; set; }
    public string? Status { get; set; }
    public decimal ProgressPercent { get; set; }
    public decimal? EstimatedBudgetValue { get; set; }
    public decimal? ProjectValue { get; set; }
    public decimal? NetValue { get; set; }
    public decimal? CashSpent { get; set; }
    public string? Description { get; set; }
    public string? ScopeOfWork { get; set; }
    public string ScrapeStatus { get; set; } = "Started"; // 'Started', 'In Process', 'Done', 'Failed'
    public string? ErrorMessage { get; set; }
    public int RetryCount { get; set; }
    public int? PageNumberDiscovered { get; set; }
    public string? LastUpdatedOn { get; set; }
    public DateTime FirstDiscoveredAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastScrapedAt { get; set; }

    public List<MeedMilestoneRecord> Milestones { get; set; } = new();
    public List<MeedStakeholderRecord> Stakeholders { get; set; } = new();
    public List<MeedBidderRecord> PotentialBidders { get; set; } = new();
    public List<MeedCapacityRecord> Capacities { get; set; } = new();
    public List<MeedPackageRecord> RelatedPackages { get; set; } = new();

    public int PhoneCount { get; set; }
    public int EmailCount { get; set; }
    public bool HasContactInfo => PhoneCount > 0 || EmailCount > 0;
}

public class MeedMilestoneRecord
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string MilestoneName { get; set; } = string.Empty;
    public string? MilestoneDate { get; set; }
    public string? Stage { get; set; }
}

public class MeedStakeholderRecord
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string RoleCategory { get; set; } = string.Empty; // Owner, Main Contractor, PMC, MEI, Consultant
    public string CompanyName { get; set; } = string.Empty;
    public string? ContactPerson { get; set; }
    public string? Designation { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? Location { get; set; }
}

public class MeedBidderRecord
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string BidderType { get; set; } = string.Empty; // Main Contractor, MEI
    public string CompanyName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Country { get; set; }
    public string? BidStatus { get; set; }
}

public class MeedCapacityRecord
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string MetricType { get; set; } = string.Empty;
    public string CapacityValue { get; set; } = string.Empty;
    public string? Details { get; set; }
}

public class MeedPackageRecord
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string PackageName { get; set; } = string.Empty;
    public string? Stage { get; set; }
    public decimal? PackageValue { get; set; }
    public string? MainContractor { get; set; }
}

public class ProjectSearchListItem
{
    public long MeedProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string ProjectUrl { get; set; } = string.Empty;
    public string? Country { get; set; }
    public string? CityTown { get; set; }
    public string? Industry { get; set; }
    public string? Sector { get; set; }
    public string? SubSector { get; set; }
    public string? Stage { get; set; }
    public string? Status { get; set; }
    public decimal? ProjectValue { get; set; }
    public decimal? NetValue { get; set; }
    public string? LastUpdatedOn { get; set; }
}
