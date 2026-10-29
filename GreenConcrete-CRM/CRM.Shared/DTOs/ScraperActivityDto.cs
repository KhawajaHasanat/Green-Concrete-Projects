namespace CRM.Shared.DTOs;

public record ScraperActivitySummaryDto
{
    public string PlatformName { get; set; } = "MEED Projects Platform";
    public DateTime SelectedDate { get; set; }
    public string SelectedDateDisplay { get; set; } = "";
    public int SelectedDateTotal { get; set; }
    public int AllTimeTotal { get; set; }
    public DateTime? LastScrapedAt { get; set; }
    public List<ScraperCountryCountDto> Countries { get; set; } = new();
    public List<ScraperDailySummaryDto> RecentDays { get; set; } = new();
}

public record ScraperCountryCountDto
{
    public string CountryCode { get; set; } = "";
    public string CountryName { get; set; } = "";
    public string Flag { get; set; } = "";
    public int Count { get; set; }
    public double Percentage { get; set; }
    public string Color { get; set; } = "#3b82f6";
}

public record ScraperDailySummaryDto
{
    public DateTime Date { get; set; }
    public string DateDisplay { get; set; } = "";
    public int TotalCount { get; set; }
    public int CountryCount { get; set; }
    public bool IsSelected { get; set; }
}
