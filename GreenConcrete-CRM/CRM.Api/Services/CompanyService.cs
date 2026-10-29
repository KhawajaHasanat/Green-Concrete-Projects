using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

// ── DTOs
public record CompanyListDto(int Id, string Name, string? Country, CompanySize Size, string? Phone, DateTime CreatedAt, int LeadCount);
public record ContactSummaryDto(int Id, string Name, ContactRole Role, string? Phone, string? Email, string? Title);
public record ProjectSummaryDto(int Id, string Name, ProjectType Type, ProjectStage Stage, decimal? EstimatedValue, decimal? EstimatedVolume, string? SiteRegion, string? Country, DateTime CreatedAt);
public record CompanyLeadSummaryDto(int Id, int? ProjectId, string? ProjectName, LeadStage Stage, int Score, decimal? EstimatedValue, DateTime CreatedAt);
public record CompanyDetailDto(int Id, string Name, string? CRNumber, string? VatNumber, CompanySize Size,
    string? Industry, string Country, string? City, string? Phone, string? Email, string? Website,
    bool IsExistingCustomer, DateTime CreatedAt, List<ContactSummaryDto> Contacts, List<ProjectSummaryDto> Projects, List<CompanyLeadSummaryDto> Leads);
public record CreateCompanyRequest(string Name, string? CRNumber, string? VatNumber, CompanySize Size,
    string? Industry, string Country, string? City, string? Phone, string? Email, string? Website);
public record UpdateCompanyRequest(string? Name, string? CRNumber, string? VatNumber, CompanySize? Size,
    string? Industry, string? Country, string? City, string? Phone, string? Email, string? Website);

public interface ICompanyService
{
    Task<PagedResult<CompanyListDto>> GetPagedAsync(string? search, string? country, int page, int pageSize);
    Task<CompanyDetailDto?> GetDetailAsync(int id);
    Task<CompanyDetailDto> CreateAsync(CreateCompanyRequest req);
    Task<CompanyDetailDto?> UpdateAsync(int id, UpdateCompanyRequest req);
    Task<bool> DeleteAsync(int id);
}

public class CompanyService : ICompanyService
{
    private readonly CrmDbContext _db;

    public CompanyService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<CompanyListDto>> GetPagedAsync(string? search, string? country, int page, int pageSize)
    {
        var q = _db.Companies.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(c => c.Name.Contains(search) || (c.Phone != null && c.Phone.Contains(search)));
        if (!string.IsNullOrWhiteSpace(country))
        {
            var cUpper = country.Trim().ToUpper();
            if (cUpper == "SA" || cUpper == "KSA")
                q = q.Where(c => c.Country == "SA" || c.Country == "KSA" || c.Country == "Saudi Arabia");
            else if (cUpper == "AE" || cUpper == "UAE")
                q = q.Where(c => c.Country == "AE" || c.Country == "UAE" || c.Country == "United Arab Emirates");
            else if (cUpper == "EG" || cUpper == "EGY")
                q = q.Where(c => c.Country == "EG" || c.Country == "EGY" || c.Country == "Egypt");
            else
                q = q.Where(c => c.Country == country);
        }

        var total = await q.CountAsync();
        var items = await q
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CompanyListDto(
                c.Id, c.Name, c.Country, c.Size, c.Phone, c.CreatedAt,
                c.Leads.Count))
            .ToListAsync();

        return new PagedResult<CompanyListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<CompanyDetailDto?> GetDetailAsync(int id)
    {
        var c = await _db.Companies
            .AsNoTracking()
            .Include(x => x.Contacts)
            .Include(x => x.Projects)
            .Include(x => x.Leads)
                .ThenInclude(l => l.Project)
            .FirstOrDefaultAsync(x => x.Id == id);

        return c is null ? null : new CompanyDetailDto(
            c.Id, c.Name, c.CRNumber, c.VatNumber, c.Size, c.Industry, c.Country, c.City,
            c.Phone, c.Email, c.Website, c.IsExistingCustomer, c.CreatedAt,
            c.Contacts.Select(ct => new ContactSummaryDto(ct.Id, ct.Name, ct.Role, ct.Phone, ct.Email, ct.Title)).ToList(),
            c.Projects.OrderByDescending(p => p.CreatedAt).Select(p => new ProjectSummaryDto(p.Id, p.Name, p.Type, p.Stage, p.EstimatedValue, p.EstimatedVolume, p.SiteRegion, p.Country, p.CreatedAt)).ToList(),
            c.Leads.OrderByDescending(l => l.CreatedAt).Select(l => new CompanyLeadSummaryDto(l.Id, l.ProjectId, l.Project != null ? l.Project.Name : null, l.Stage, l.Score, l.Project != null ? l.Project.EstimatedValue : null, l.CreatedAt)).ToList());
    }

    public async Task<CompanyDetailDto> CreateAsync(CreateCompanyRequest req)
    {
        var c = new Company
        {
            Name    = req.Name,   CRNumber = req.CRNumber, VatNumber = req.VatNumber,
            Size    = req.Size,   Industry = req.Industry, Country   = req.Country,
            City    = req.City,   Phone    = req.Phone,    Email     = req.Email,
            Website = req.Website
        };
        _db.Companies.Add(c);
        await _db.SaveChangesAsync();
        return (await GetDetailAsync(c.Id))!;
    }

    public async Task<CompanyDetailDto?> UpdateAsync(int id, UpdateCompanyRequest req)
    {
        var c = await _db.Companies.FindAsync(id);
        if (c is null) return null;
        if (req.Name    != null) c.Name    = req.Name;
        if (req.CRNumber != null) c.CRNumber = req.CRNumber;
        if (req.Size.HasValue)   c.Size    = req.Size.Value;
        if (req.Country != null) c.Country = req.Country;
        if (req.City    != null) c.City    = req.City;
        if (req.Phone   != null) c.Phone   = req.Phone;
        if (req.Email   != null) c.Email   = req.Email;
        c.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await GetDetailAsync(id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var c = await _db.Companies.FindAsync(id);
        if (c is null) return false;
        _db.Companies.Remove(c);
        await _db.SaveChangesAsync();
        return true;
    }
}
