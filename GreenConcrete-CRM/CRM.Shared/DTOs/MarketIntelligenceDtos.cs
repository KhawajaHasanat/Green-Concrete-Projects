namespace CRM.Shared.DTOs;

public class MarketIntelligenceSummaryDto
{
    public int TotalInternalCustomers { get; set; }
    public int MatchedClients { get; set; }
    public int UnlistedOpportunities { get; set; }
    public int ListedProjects { get; set; }
    public decimal UnlistedPipelineValueM { get; set; }
    public int DistinctUnlistedProjects { get; set; }
}

public class MarketIntelligenceProjectDto
{
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string MeedCompanyName { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public int InternalId { get; set; }
    public long MeedProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string? CityTown { get; set; }
    public string? LocationData { get; set; }
    public decimal? NetValue { get; set; }
    public string? Stage { get; set; }
    public string? Status { get; set; }
    public string? LastUpdatedOn { get; set; }
    public string? MeedUrl { get; set; }
    public string? RoleCategory { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsListed { get; set; }
    public int TotalRecords { get; set; }
}

public class MarketIntelligenceClientMatrixDto
{
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public int TotalMeedProjects { get; set; }
    public int UnlistedProjects { get; set; }
    public int ListedProjects { get; set; }
    public decimal UnlistedValueM { get; set; }
    public decimal InHandValueM { get; set; }
    public decimal TotalPipelineValueM { get; set; }
    public int InternalProjectCount { get; set; }
    public int TotalRecords { get; set; }
}

public class MarketInternalProjectDto
{
    public string ProjectCode { get; set; } = string.Empty;
    public string CustomerCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string? ProjectLocation { get; set; }
    public string? MainSupplyLocation { get; set; }
    public decimal? TotalProjectQty { get; set; }
    public DateTime? StartDate { get; set; }
    public string? Duration { get; set; }
    public string? ClientName { get; set; }
    public string? ConsultantName { get; set; }
    public string? SalesPerson { get; set; }
    public string? EnquiryType { get; set; }
    public string? PayTerm { get; set; }
    public string? PossibilityToSuccess { get; set; }
    public string? BDMName { get; set; }
}

public class ClientProjectsDetailDto
{
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public decimal UnlistedValueM { get; set; }
    public decimal InHandValueM { get; set; }
    public decimal TotalPipelineValueM { get; set; }
    public List<MarketIntelligenceProjectDto> UnlistedProjects { get; set; } = [];
    public List<MarketIntelligenceProjectDto> ListedProjects { get; set; } = [];
    public List<MarketInternalProjectDto> InternalProjects { get; set; } = [];
}
