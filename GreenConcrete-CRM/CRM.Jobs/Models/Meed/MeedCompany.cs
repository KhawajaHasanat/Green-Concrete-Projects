namespace CRM.Jobs.Models.Meed;

public class MeedCompany
{
    public long Id { get; set; }
    public long? ProjectId { get; set; }
    public long? CompanyId { get; set; }
    public string? CompanyName { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
