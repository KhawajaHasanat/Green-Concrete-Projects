using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public record ContactListDto(int Id, int CompanyId, string CompanyName, string? Country, string Name, string? Title, ContactRole Role, string? Phone, string? Email);
public record ContactLeadSummaryDto(int Id, int? ProjectId, string? ProjectName, LeadStage Stage, int Score, decimal? EstimatedValue, string? SiteRegion, DateTime CreatedAt);
public record ContactDetailDto(
    int Id, int CompanyId, string CompanyName, string? CompanyCountry, string? CompanyCity, string? CompanyPhone,
    string? CompanyWebsite, string? CompanyIndustry, string Name, string? Title, string? Department,
    ContactRole Role, string? Phone, string? Email, string? WhatsAppNumber, bool IsPrimary,
    bool ConsentGiven, DateTime? ConsentDate, DateTime CreatedAt, DateTime UpdatedAt,
    List<ContactLeadSummaryDto> Leads);

public record CreateContactRequest(int CompanyId, string Name, ContactRole Role, string? Phone, string? Email, string? WhatsAppNumber, string? Title, bool IsPrimary);
public record UpdateContactRequest(string? Name, ContactRole? Role, string? Phone, string? Email, string? WhatsAppNumber, bool? IsPrimary, bool? ConsentGiven);

public interface IContactService
{
    Task<PagedResult<ContactListDto>> GetPagedAsync(int? companyId, string? search, string? country, int page, int pageSize);
    Task<Contact?> GetByIdAsync(int id);
    Task<ContactDetailDto?> GetDetailAsync(int id);
    Task<Contact> CreateAsync(CreateContactRequest req);
    Task<Contact?> UpdateAsync(int id, UpdateContactRequest req);
    Task<bool> DeleteAsync(int id);
}

public class ContactService : IContactService
{
    private readonly CrmDbContext _db;
    public ContactService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<ContactListDto>> GetPagedAsync(int? companyId, string? search, string? country, int page, int pageSize)
    {
        var q = _db.Contacts.AsNoTracking().Include(c => c.Company).AsQueryable();
        if (companyId.HasValue) q = q.Where(c => c.CompanyId == companyId.Value);
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(c => c.Name.Contains(search) || (c.Phone != null && c.Phone.Contains(search)) || (c.Company != null && c.Company.Name.Contains(search)));
        if (!string.IsNullOrWhiteSpace(country))
        {
            var cUpper = country.Trim().ToUpper();
            if (cUpper == "SA" || cUpper == "KSA")
                q = q.Where(c => c.Company != null && (c.Company.Country == "SA" || c.Company.Country == "KSA" || c.Company.Country == "Saudi Arabia"));
            else if (cUpper == "AE" || cUpper == "UAE")
                q = q.Where(c => c.Company != null && (c.Company.Country == "AE" || c.Company.Country == "UAE" || c.Company.Country == "United Arab Emirates"));
            else if (cUpper == "EG" || cUpper == "EGY")
                q = q.Where(c => c.Company != null && (c.Company.Country == "EG" || c.Company.Country == "EGY" || c.Company.Country == "Egypt"));
            else
                q = q.Where(c => c.Company != null && c.Company.Country == country);
        }

        var total = await q.CountAsync();
        var items = await q
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new ContactListDto(c.Id, c.CompanyId, c.Company.Name, c.Company.Country, c.Name, c.Title, c.Role, c.Phone, c.Email))
            .ToListAsync();

        return new PagedResult<ContactListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public Task<Contact?> GetByIdAsync(int id) =>
        _db.Contacts.AsNoTracking().Include(c => c.Company).FirstOrDefaultAsync(c => c.Id == id);

    public async Task<ContactDetailDto?> GetDetailAsync(int id)
    {
        var c = await _db.Contacts
            .AsNoTracking()
            .Include(x => x.Company)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (c is null) return null;

        var leads = await _db.Leads
            .AsNoTracking()
            .Include(l => l.Project)
            .Where(l => l.ContactId == id || l.CompanyId == c.CompanyId)
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => new ContactLeadSummaryDto(
                l.Id,
                l.ProjectId,
                l.Project != null ? l.Project.Name : null,
                l.Stage,
                l.Score,
                l.Project != null ? l.Project.EstimatedValue : null,
                l.Project != null ? l.Project.SiteRegion : null,
                l.CreatedAt))
            .ToListAsync();

        return new ContactDetailDto(
            c.Id,
            c.CompanyId,
            c.Company?.Name ?? "Unknown Company",
            c.Company?.Country,
            c.Company?.City,
            c.Company?.Phone,
            c.Company?.Website,
            c.Company?.Industry,
            c.Name,
            c.Title,
            c.Department,
            c.Role,
            c.Phone,
            c.Email,
            c.WhatsAppNumber,
            c.IsPrimary,
            c.ConsentGiven,
            c.ConsentDate,
            c.CreatedAt,
            c.UpdatedAt,
            leads
        );
    }

    public async Task<Contact> CreateAsync(CreateContactRequest req)
    {
        var c = new Contact
        {
            CompanyId      = req.CompanyId,   Name           = req.Name,
            Role           = req.Role,        Phone          = req.Phone,
            Email          = req.Email,       WhatsAppNumber = req.WhatsAppNumber,
            Title          = req.Title,       IsPrimary      = req.IsPrimary
        };
        _db.Contacts.Add(c);
        await _db.SaveChangesAsync();
        return c;
    }

    public async Task<Contact?> UpdateAsync(int id, UpdateContactRequest req)
    {
        var c = await _db.Contacts.FindAsync(id);
        if (c is null) return null;
        if (req.Name != null)           c.Name           = req.Name;
        if (req.Role.HasValue)          c.Role           = req.Role.Value;
        if (req.Phone != null)          c.Phone          = req.Phone;
        if (req.Email != null)          c.Email          = req.Email;
        if (req.WhatsAppNumber != null) c.WhatsAppNumber = req.WhatsAppNumber;
        if (req.IsPrimary.HasValue)     c.IsPrimary      = req.IsPrimary.Value;
        if (req.ConsentGiven.HasValue)
        {
            c.ConsentGiven = req.ConsentGiven.Value;
            c.ConsentDate  = DateTime.UtcNow;
        }
        c.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return c;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var c = await _db.Contacts.FindAsync(id);
        if (c is null) return false;
        _db.Contacts.Remove(c);
        await _db.SaveChangesAsync();
        return true;
    }
}
