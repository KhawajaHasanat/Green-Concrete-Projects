using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public record QuotationListDto(int Id, string Number, string OpportunityName, string CompanyName, decimal TotalAmount, string Status, DateTime Date, DateTime? ValidUntil);
public record QuotationDetailDto(int Id, int OpportunityId, string OpportunityName, string Number, DateTime Date, DateTime? ValidUntil, decimal TotalAmount, string Status, string? Notes, DateTime CreatedAt, DateTime UpdatedAt);
public record CreateQuotationRequest(int OpportunityId, string Number, DateTime? ValidUntil, decimal TotalAmount, string Status, string? Notes);
public record UpdateQuotationRequest(string? Number, DateTime? ValidUntil, decimal? TotalAmount, string? Status, string? Notes);

public interface IQuotationService
{
    Task<PagedResult<QuotationListDto>> GetPagedAsync(string? search, string? status, int page, int pageSize);
    Task<QuotationDetailDto?> GetByIdAsync(int id);
    Task<QuotationDetailDto> CreateAsync(CreateQuotationRequest req);
    Task<QuotationDetailDto?> UpdateAsync(int id, UpdateQuotationRequest req);
    Task<bool> DeleteAsync(int id);
}

public class QuotationService : IQuotationService
{
    private readonly CrmDbContext _db;
    public QuotationService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<QuotationListDto>> GetPagedAsync(string? search, string? status, int page, int pageSize)
    {
        var q = _db.Quotations.AsNoTracking().Include(q => q.Opportunity).ThenInclude(o => o.Lead).ThenInclude(l => l.Company).AsQueryable();

        if (!string.IsNullOrEmpty(search))
            q = q.Where(x => x.Number.Contains(search) || x.Opportunity.Name.Contains(search));

        if (!string.IsNullOrEmpty(status))
            q = q.Where(x => x.Status == status);

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new QuotationListDto(
                x.Id, x.Number, x.Opportunity.Name, 
                x.Opportunity.Lead.Company != null ? x.Opportunity.Lead.Company.Name : "N/A", 
                x.TotalAmount, x.Status, x.Date, x.ValidUntil))
            .ToListAsync();

        return new PagedResult<QuotationListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<QuotationDetailDto?> GetByIdAsync(int id)
    {
        var q = await _db.Quotations.AsNoTracking().Include(x => x.Opportunity).FirstOrDefaultAsync(x => x.Id == id);
        return q == null ? null : MapDetail(q);
    }

    public async Task<QuotationDetailDto> CreateAsync(CreateQuotationRequest req)
    {
        var q = new Quotation
        {
            OpportunityId = req.OpportunityId,
            Number = req.Number,
            ValidUntil = req.ValidUntil,
            TotalAmount = req.TotalAmount,
            Status = req.Status,
            Notes = req.Notes,
            Date = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.Quotations.Add(q);
        await _db.SaveChangesAsync();

        var loaded = await _db.Quotations.Include(x => x.Opportunity).FirstAsync(x => x.Id == q.Id);
        return MapDetail(loaded);
    }

    public async Task<QuotationDetailDto?> UpdateAsync(int id, UpdateQuotationRequest req)
    {
        var q = await _db.Quotations.Include(x => x.Opportunity).FirstOrDefaultAsync(x => x.Id == id);
        if (q == null) return null;

        if (req.Number != null) q.Number = req.Number;
        if (req.ValidUntil.HasValue) q.ValidUntil = req.ValidUntil;
        if (req.TotalAmount.HasValue) q.TotalAmount = req.TotalAmount.Value;
        if (req.Status != null) q.Status = req.Status;
        if (req.Notes != null) q.Notes = req.Notes;

        q.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return MapDetail(q);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var q = await _db.Quotations.FindAsync(id);
        if (q == null) return false;
        _db.Quotations.Remove(q);
        await _db.SaveChangesAsync();
        return true;
    }

    private static QuotationDetailDto MapDetail(Quotation q) => new(
        q.Id, q.OpportunityId, q.Opportunity?.Name ?? "Unknown", q.Number, q.Date, q.ValidUntil,
        q.TotalAmount, q.Status, q.Notes, q.CreatedAt, q.UpdatedAt);
}
