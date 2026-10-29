using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class Contact
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ContactRole Role { get; set; } = ContactRole.Other;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? WhatsAppNumber { get; set; }
    public string? Title { get; set; }
    public string? Department { get; set; }
    public string? TenderNumber { get; set; }
    public bool IsPrimary { get; set; } = false;
    public bool ConsentGiven { get; set; } = false;     // PDPL compliance
    public DateTime? ConsentDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // ── Navigation
    public Company Company { get; set; } = null!;
    public ICollection<Lead> Leads { get; set; } = [];
}
