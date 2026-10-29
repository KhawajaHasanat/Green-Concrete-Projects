using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public record ProjectListDto(int Id, string Name, string CompanyName, string? Country, ProjectType Type, ProjectStage Stage, decimal? EstimatedValue, decimal? EstimatedVolume, string? SiteRegion, DateTime CreatedAt, string? TenderNumber = null);
public record ProjectContactDto(int Id, string Name, ContactRole Role, string? Phone, string? Email, string? Title);
public record ProjectDetailDto(
    int Id,
    int CompanyId,
    string CompanyName,
    string? CompanyCountry,
    string? CompanyPhone,
    string Name,
    ProjectType Type,
    ProjectStage Stage,
    decimal? EstimatedValue,
    decimal? EstimatedVolume,
    DateTime? StartDate,
    DateTime? EndDate,
    string? Country,
    string? SiteRegion,
    string? SiteAddress,
    string? TenderNumber,
    string? Description,
    int? LeadId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<ProjectContactDto> Contacts);
public record CreateProjectRequest(int CompanyId, string Name, ProjectType Type, ProjectStage Stage, decimal? EstimatedValue, decimal? EstimatedVolume, DateTime? StartDate, DateTime? EndDate, string? SiteRegion, string? SiteAddress, string? TenderNumber, string? Description);
public record UpdateProjectRequest(string? Name, ProjectType? Type, ProjectStage? Stage, decimal? EstimatedValue, decimal? EstimatedVolume, DateTime? StartDate, DateTime? EndDate, string? SiteRegion, string? SiteAddress, string? TenderNumber, string? Description);

public interface IProjectService
{
    Task<PagedResult<ProjectListDto>> GetPagedAsync(string? search, ProjectStage? stage, string? country, int page, int pageSize);
    Task<ProjectDetailDto?> GetByIdAsync(int id);
    Task<ProjectDetailDto> CreateAsync(CreateProjectRequest req);
    Task<ProjectDetailDto?> UpdateAsync(int id, UpdateProjectRequest req);
    Task<bool> DeleteAsync(int id);
}

public class ProjectService : IProjectService
{
    private readonly CrmDbContext _db;
    public ProjectService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<ProjectListDto>> GetPagedAsync(string? search, ProjectStage? stage, string? country, int page, int pageSize)
    {
        var q = _db.Projects.AsNoTracking().Include(p => p.Company).AsQueryable();

        if (!string.IsNullOrEmpty(search))
            q = q.Where(p => p.Name.Contains(search) || (p.TenderNumber != null && p.TenderNumber.Contains(search)) || (p.Company != null && p.Company.Name.Contains(search)));
        
        if (stage.HasValue)
            q = q.Where(p => p.Stage == stage.Value);

        if (!string.IsNullOrWhiteSpace(country))
        {
            var cUpper = country.Trim().ToUpper();
            if (cUpper == "SA" || cUpper == "KSA")
                q = q.Where(p => (p.Country == "SA" || p.Country == "KSA" || p.Country == "Saudi Arabia") ||
                                 (p.SiteAddress != null && (p.SiteAddress.Contains("Saudi") || p.SiteAddress.Contains("SA"))) ||
                                 (p.SiteRegion != null && (p.SiteRegion.Contains("Saudi") || p.SiteRegion.Contains("Riyadh") || p.SiteRegion.Contains("Jeddah") || p.SiteRegion.Contains("Dammam") || p.SiteRegion.Contains("Tabuk") || p.SiteRegion.Contains("Madinah") || p.SiteRegion.Contains("Makkah"))));
            else if (cUpper == "AE" || cUpper == "UAE")
                q = q.Where(p => (p.Country == "AE" || p.Country == "UAE" || p.Country == "United Arab Emirates") ||
                                 (p.SiteAddress != null && (p.SiteAddress.Contains("AE") || p.SiteAddress.Contains("UAE") || p.SiteAddress.Contains("Emirates"))) ||
                                 (p.SiteRegion != null && (p.SiteRegion.Contains("Dubai") || p.SiteRegion.Contains("Abu Dhabi") || p.SiteRegion.Contains("Sharjah") || p.SiteRegion.Contains("UAE") || p.SiteRegion.Contains("Emirates") || p.SiteRegion.Contains("Ras Al-Khaimah") || p.SiteRegion.Contains("Ajman") || p.SiteRegion.Contains("Fujairah"))));
            else if (cUpper == "EG" || cUpper == "EGY")
                q = q.Where(p => (p.Country == "EG" || p.Country == "EGY" || p.Country == "Egypt") ||
                                 (p.SiteAddress != null && (p.SiteAddress.Contains("EG") || p.SiteAddress.Contains("Egypt"))) ||
                                 (p.SiteRegion != null && (p.SiteRegion.Contains("Egypt") || p.SiteRegion.Contains("Cairo") || p.SiteRegion.Contains("Alexandria") || p.SiteRegion.Contains("Suez") || p.SiteRegion.Contains("Giza"))));
            else
                q = q.Where(p => p.Country == country || (p.Company != null && p.Company.Country == country));
        }

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new ProjectListDto(p.Id, p.Name, p.Company.Name, p.Country ?? (p.Company != null ? p.Company.Country : null), p.Type, p.Stage, p.EstimatedValue, p.EstimatedVolume, p.SiteRegion, p.CreatedAt, p.TenderNumber))
            .ToListAsync();

        return new PagedResult<ProjectListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<ProjectDetailDto?> GetByIdAsync(int id)
    {
        var p = await _db.Projects
            .AsNoTracking()
            .Include(x => x.Company)
                .ThenInclude(c => c.Contacts)
            .Include(x => x.Leads)
            .FirstOrDefaultAsync(x => x.Id == id);
        return p == null ? null : MapDetail(p);
    }

    public async Task<ProjectDetailDto> CreateAsync(CreateProjectRequest req)
    {
        var p = new Project
        {
            CompanyId = req.CompanyId,
            Name = req.Name,
            Type = req.Type,
            Stage = req.Stage,
            EstimatedValue = req.EstimatedValue,
            EstimatedVolume = req.EstimatedVolume,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            SiteRegion = req.SiteRegion,
            SiteAddress = req.SiteAddress,
            TenderNumber = req.TenderNumber,
            Description = req.Description,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.Projects.Add(p);
        await _db.SaveChangesAsync();

        var loaded = await _db.Projects.Include(x => x.Company).ThenInclude(c => c.Contacts).Include(x => x.Leads).FirstAsync(x => x.Id == p.Id);
        return MapDetail(loaded);
    }

    public async Task<ProjectDetailDto?> UpdateAsync(int id, UpdateProjectRequest req)
    {
        var p = await _db.Projects.Include(x => x.Company).ThenInclude(c => c.Contacts).Include(x => x.Leads).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return null;

        if (req.Name != null) p.Name = req.Name;
        if (req.Type.HasValue) p.Type = req.Type.Value;
        if (req.Stage.HasValue) p.Stage = req.Stage.Value;
        if (req.EstimatedValue.HasValue) p.EstimatedValue = req.EstimatedValue;
        if (req.EstimatedVolume.HasValue) p.EstimatedVolume = req.EstimatedVolume;
        if (req.StartDate.HasValue) p.StartDate = req.StartDate;
        if (req.EndDate.HasValue) p.EndDate = req.EndDate;
        if (req.SiteRegion != null) p.SiteRegion = req.SiteRegion;
        if (req.SiteAddress != null) p.SiteAddress = req.SiteAddress;
        if (req.TenderNumber != null) p.TenderNumber = req.TenderNumber;
        if (req.Description != null) p.Description = req.Description;

        p.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return MapDetail(p);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var p = await _db.Projects.FindAsync(id);
        if (p == null) return false;
        _db.Projects.Remove(p);
        await _db.SaveChangesAsync();
        return true;
    }

    private static ProjectDetailDto MapDetail(Project p) => new(
        p.Id,
        p.CompanyId,
        p.Company != null ? p.Company.Name : "—",
        p.Company != null ? p.Company.Country : null,
        p.Company != null ? p.Company.Phone : null,
        p.Name,
        p.Type,
        p.Stage,
        p.EstimatedValue,
        p.EstimatedVolume,
        p.StartDate,
        p.EndDate,
        p.Country ?? (p.Company != null ? p.Company.Country : null),
        p.SiteRegion,
        p.SiteAddress,
        p.TenderNumber,
        p.Description,
        p.Leads != null ? p.Leads.FirstOrDefault()?.Id : null,
        p.CreatedAt,
        p.UpdatedAt,
        p.Company?.Contacts != null
            ? p.Company.Contacts.Select(ct => new ProjectContactDto(ct.Id, ct.Name, ct.Role, ct.Phone, ct.Email, ct.Title)).ToList()
            : new List<ProjectContactDto>());
}
