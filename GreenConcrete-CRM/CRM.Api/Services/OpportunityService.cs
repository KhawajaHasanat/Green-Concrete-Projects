using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public record OpportunityListDto(int Id, string Name, string LeadName, string Stage, decimal? Value, decimal? Probability, DateTime? CloseDate, DateTime CreatedAt);
public record OpportunityDetailDto(int Id, int LeadId, string LeadName, string Name, decimal? Value, decimal? EstimatedVolume, string Stage, DateTime? CloseDate, decimal? Probability, string? LostReason, DateTime CreatedAt, DateTime UpdatedAt);
public record CreateOpportunityRequest(int LeadId, string Name, decimal? Value, decimal? EstimatedVolume, string Stage, DateTime? CloseDate, decimal? Probability);
public record UpdateOpportunityRequest(string? Name, decimal? Value, decimal? EstimatedVolume, string? Stage, DateTime? CloseDate, decimal? Probability, string? LostReason);

public interface IOpportunityService
{
    Task<PagedResult<OpportunityListDto>> GetPagedAsync(string? search, string? stage, int page, int pageSize);
    Task<OpportunityDetailDto?> GetByIdAsync(int id);
    Task<OpportunityDetailDto> CreateAsync(CreateOpportunityRequest req);
    Task<OpportunityDetailDto?> UpdateAsync(int id, UpdateOpportunityRequest req);
    Task<bool> DeleteAsync(int id);
}

public class OpportunityService : IOpportunityService
{
    private readonly CrmDbContext _db;
    public OpportunityService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<OpportunityListDto>> GetPagedAsync(string? search, string? stage, int page, int pageSize)
    {
        var q = _db.Opportunities.AsNoTracking().Include(o => o.Lead).AsQueryable();

        if (!string.IsNullOrEmpty(search))
            q = q.Where(o => o.Name.Contains(search) || o.Lead.Contact.Name.Contains(search));

        if (!string.IsNullOrEmpty(stage))
            q = q.Where(o => o.Stage == stage);

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(o => new OpportunityListDto(o.Id, o.Name, o.Lead.Contact.Name, o.Stage, o.Value, o.Probability, o.CloseDate, o.CreatedAt))
            .ToListAsync();

        return new PagedResult<OpportunityListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<OpportunityDetailDto?> GetByIdAsync(int id)
    {
        var o = await _db.Opportunities.AsNoTracking().Include(x => x.Lead).ThenInclude(l => l.Contact).FirstOrDefaultAsync(x => x.Id == id);
        return o == null ? null : MapDetail(o);
    }

    public async Task<OpportunityDetailDto> CreateAsync(CreateOpportunityRequest req)
    {
        var o = new Opportunity
        {
            LeadId = req.LeadId,
            Name = req.Name,
            Value = req.Value,
            EstimatedVolume = req.EstimatedVolume,
            Stage = req.Stage,
            CloseDate = req.CloseDate,
            Probability = req.Probability,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.Opportunities.Add(o);
        await _db.SaveChangesAsync();

        var loaded = await _db.Opportunities.Include(x => x.Lead).ThenInclude(l => l.Contact).FirstAsync(x => x.Id == o.Id);
        return MapDetail(loaded);
    }

    public async Task<OpportunityDetailDto?> UpdateAsync(int id, UpdateOpportunityRequest req)
    {
        var o = await _db.Opportunities.Include(x => x.Lead).ThenInclude(l => l.Contact).FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return null;

        if (req.Name != null) o.Name = req.Name;
        if (req.Value.HasValue) o.Value = req.Value;
        if (req.EstimatedVolume.HasValue) o.EstimatedVolume = req.EstimatedVolume;
        if (req.Stage != null) o.Stage = req.Stage;
        if (req.CloseDate.HasValue) o.CloseDate = req.CloseDate;
        if (req.Probability.HasValue) o.Probability = req.Probability;
        if (req.LostReason != null) o.LostReason = req.LostReason;

        o.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return MapDetail(o);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var o = await _db.Opportunities.FindAsync(id);
        if (o == null) return false;
        _db.Opportunities.Remove(o);
        await _db.SaveChangesAsync();
        return true;
    }

    private static OpportunityDetailDto MapDetail(Opportunity o) => new(
        o.Id, o.LeadId, o.Lead?.Contact != null ? o.Lead.Contact.Name : "Unknown Lead",
        o.Name, o.Value, o.EstimatedVolume, o.Stage, o.CloseDate, o.Probability, o.LostReason, o.CreatedAt, o.UpdatedAt);
}
