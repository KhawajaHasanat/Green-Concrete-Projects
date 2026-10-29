namespace CRM.Jobs.Models.Meed;

public class MeedContractor
{
    public long Id { get; set; }
    public string? ProjectId { get; set; }
    public string? CompanyId { get; set; }
    public string? CompanyName { get; set; }
    public string? CompanyType { get; set; }
    public string? CompanyLocation { get; set; }
    public string? ContactType { get; set; }
    public string? Phone { get; set; }
    public string? Website { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
