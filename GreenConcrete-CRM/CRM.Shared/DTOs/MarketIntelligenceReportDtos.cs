namespace CRM.Shared.DTOs;

public class MarketIntelligenceReportDto
{
    public int ReportYear { get; set; } = DateTime.UtcNow.Year;
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;

    public ExecutiveDashboardDto Executive { get; set; } = new();
    public List<CountryComparisonRowDto> CountryComparisonRows { get; set; } = new();
    public CountryComparisonRowDto TotalComparisonRow { get; set; } = new();

    public CountryDetailDto SaudiArabia { get; set; } = new();
    public CountryDetailDto UnitedArabEmirates { get; set; } = new();
    public CountryDetailDto Egypt { get; set; } = new();

    public List<ClientRankingItemDto> Top25Combined { get; set; } = new();
}

public class ExecutiveDashboardDto
{
    public int MeedClients { get; set; }
    public int ErpClients { get; set; }
    public int MeedProjects { get; set; }
    public int ErpProjects { get; set; }
    public int ErpInHand { get; set; }
    public double ErpInHandPercentage => ErpProjects > 0 ? Math.Round((double)ErpInHand / ErpProjects * 100.0, 1) : 0.0;
    public int UnderConstruction { get; set; }
    public int Awarded { get; set; }
    public int OnHold { get; set; }
    public int Cancelled { get; set; }
    public int OnHoldCancelledTotal => OnHold + Cancelled;
}

public class CountryComparisonRowDto
{
    public string CountryName { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public int MeedClients { get; set; }
    public int ErpClients { get; set; }
    public int MeedProjects { get; set; }
    public int ErpProjects { get; set; }
    public int ErpInHand { get; set; }
    public double ErpInHandPercentage => ErpProjects > 0 ? Math.Round((double)ErpInHand / ErpProjects * 100.0, 1) : 0.0;
    public int UnderConstruction { get; set; }
    public int OnHold { get; set; }
    public int Awarded { get; set; }
    public int Cancelled { get; set; }
}

public class CountryDetailDto
{
    public string CountryCode { get; set; } = string.Empty; // KSA, UAE, EGY
    public string CountryName { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string AccentColorHex { get; set; } = "#00966D";

    public int MeedClients { get; set; }
    public int ErpClients { get; set; }
    public int MeedProjects { get; set; }
    public int ErpProjects { get; set; }
    public int ErpInHand { get; set; }
    public double ErpInHandPercentage => ErpProjects > 0 ? Math.Round((double)ErpInHand / ErpProjects * 100.0, 1) : 0.0;
    public int UnderConstruction { get; set; }
    public int Awarded { get; set; }
    public int OnHold { get; set; }
    public int Cancelled { get; set; }
    public int OnHoldCancelledTotal => OnHold + Cancelled;

    public List<ClientRankingItemDto> TopClients { get; set; } = new();
    public List<KsaClientComparisonItemDto>? KsaComparisons { get; set; }
    public string? SourceNote { get; set; }
}

public class ClientRankingItemDto
{
    public int Rank { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public int MeedProjects { get; set; }
    public int ErpProjects { get; set; }
    public int InHandListed { get; set; }
    public int UnlistedOpportunity { get; set; }
    public int UnderConstruction { get; set; }
    public int OnHold { get; set; }
    public int Awarded { get; set; }
    public int Cancelled { get; set; }
}

public class KsaClientComparisonItemDto
{
    public int MeedRank { get; set; }
    public string MeedClient { get; set; } = string.Empty;
    public int MeedProjects { get; set; }
    public string ErpCustomer { get; set; } = string.Empty;
    public int ErpProjects { get; set; }
}
