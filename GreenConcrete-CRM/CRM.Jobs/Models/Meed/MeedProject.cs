namespace CRM.Jobs.Models.Meed;

public class MeedProject
{
    public long Id { get; set; }
    public long ProjectId { get; set; }
    public string? MEEDTitle { get; set; }
    public string? MEEDCityTown { get; set; }
    public string? MEEDCountry { get; set; }
    public decimal? ProjectValue { get; set; }
    public decimal? MEEDContractValue { get; set; }
    public string? MEEDStage { get; set; }
    public string? LocationData { get; set; }
    public string? MEEDSector { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
