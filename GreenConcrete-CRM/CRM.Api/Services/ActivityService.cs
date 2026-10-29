using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public record ActivityDto(int Id, int LeadId, ActivityType Type, string Subject, string? Description,
    DateTime? DueDate, DateTime? CompletedDate, bool IsCompleted, int? AssignedToId, string? AssignedToName, DateTime CreatedAt);
public record CreateActivityRequest(int LeadId, ActivityType Type, string Subject, string? Description, DateTime? DueDate, int? AssignedToId);
public record CompleteActivityRequest(string? Notes);

public interface IActivityService
{
    Task<PagedResult<ActivityDto>> GetForLeadAsync(int leadId, int page, int pageSize);
    Task<ActivityDto> CreateAsync(CreateActivityRequest req, int byUserId);
    Task<ActivityDto?> CompleteAsync(int id, int byUserId);
    Task<bool> DeleteAsync(int id);
    Task<PagedResult<ActivityDto>> GetMyActivitiesAsync(int userId, int page, int pageSize);
}

public class ActivityService : IActivityService
{
    private readonly CrmDbContext _db;
    public ActivityService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<ActivityDto>> GetForLeadAsync(int leadId, int page, int pageSize)
    {
        var q = _db.Activities.AsNoTracking()
            .Include(a => a.AssignedTo)
            .Where(a => a.LeadId == leadId)
            .OrderByDescending(a => a.CreatedAt);

        var total = await q.CountAsync();
        var items = await q.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => Map(a)).ToListAsync();

        return new PagedResult<ActivityDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<PagedResult<ActivityDto>> GetMyActivitiesAsync(int userId, int page, int pageSize)
    {
        var q = _db.Activities.AsNoTracking()
            .Include(a => a.AssignedTo)
            .Where(a => a.AssignedToId == userId)
            .OrderBy(a => a.IsCompleted).ThenBy(a => a.DueDate);

        var total = await q.CountAsync();
        var items = await q.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => Map(a)).ToListAsync();

        return new PagedResult<ActivityDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<ActivityDto> CreateAsync(CreateActivityRequest req, int byUserId)
    {
        var a = new Activity
        {
            LeadId       = req.LeadId,     Type        = req.Type,
            Subject      = req.Subject,    Description = req.Description,
            DueDate      = req.DueDate,    AssignedToId = req.AssignedToId ?? byUserId,
            IsCompleted  = false
        };
        _db.Activities.Add(a);

        // Update last activity timestamp on the lead
        await _db.Leads.Where(l => l.Id == req.LeadId)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.LastActivityAt, DateTime.UtcNow));

        await _db.SaveChangesAsync();

        var loaded = await _db.Activities.Include(x => x.AssignedTo).FirstAsync(x => x.Id == a.Id);
        return Map(loaded);
    }

    public async Task<ActivityDto?> CompleteAsync(int id, int byUserId)
    {
        var a = await _db.Activities.Include(x => x.AssignedTo).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return null;
        a.IsCompleted   = true;
        a.CompletedDate = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Map(a);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var a = await _db.Activities.FindAsync(id);
        if (a is null) return false;
        _db.Activities.Remove(a);
        await _db.SaveChangesAsync();
        return true;
    }

    private static ActivityDto Map(Activity a) => new(
        a.Id, a.LeadId, a.Type, a.Subject, a.Description,
        a.DueDate, a.CompletedDate, a.IsCompleted,
        a.AssignedToId, a.AssignedTo?.FullName, a.CreatedAt);
}
