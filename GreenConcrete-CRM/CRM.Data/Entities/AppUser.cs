using CRM.Shared.Enums;

namespace CRM.Data.Entities;

public class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Sales;
    public bool IsActive { get; set; } = true;
    public string? AllowedPages { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }

    // ── Navigation
    public ICollection<Lead> AssignedLeads { get; set; } = [];
    public ICollection<Activity> Activities { get; set; } = [];

    // ── Computed
    public string FullName => $"{FirstName} {LastName}".Trim();
}
