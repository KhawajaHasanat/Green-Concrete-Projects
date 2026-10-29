namespace CRM.Shared.DTOs;

public record LeadTrendDataDto
{
    public List<string> Months { get; set; } = new();
    public List<string> FullMonths { get; set; } = new();
    public Dictionary<string, List<int>> SeriesByCountry { get; set; } = new();
    public Dictionary<string, int> TotalByCountry { get; set; } = new();
    public Dictionary<string, int> AllTimeByCountry { get; set; } = new();

    // Per-country month-over-month stats for KPI cards.
    // Keys: "ALL", "SA", "AE", "EG", "IQ", "JO", "LB", "SY"
    public Dictionary<string, int> CurrentMonthLeads        { get; set; } = new();
    public Dictionary<string, int> PreviousMonthLeads       { get; set; } = new();
    public Dictionary<string, int> CurrentMonthQualified    { get; set; } = new();
    public Dictionary<string, int> PreviousMonthQualified   { get; set; } = new();
    public Dictionary<string, int> CurrentMonthOpportunities{ get; set; } = new();
    public Dictionary<string, int> PreviousMonthOpportunities{ get; set; } = new();
    public Dictionary<string, int> CurrentMonthWon          { get; set; } = new();
    public Dictionary<string, int> PreviousMonthWon         { get; set; } = new();
}
