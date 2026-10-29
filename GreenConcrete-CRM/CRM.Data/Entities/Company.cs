using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class Company
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? CRNumber { get; set; }           // Commercial Registration No.
    public string? VatNumber { get; set; }
    public string? TaxCategory { get; set; }
    public CompanySize Size { get; set; } = CompanySize.SME;
    public string? Industry { get; set; }
    public string Country { get; set; } = "SA";     // ISO-3166 2-letter
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Website { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsExistingCustomer { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public ICollection<Contact> Contacts { get; set; } = [];
    public ICollection<Project> Projects { get; set; } = [];
    public ICollection<Lead> Leads { get; set; } = [];
}
