using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public record ContractListDto(int Id, string Number, string QuotationNumber, string CompanyName, decimal Value, string Status, DateTime SignedDate, DateTime? StartDate, DateTime? EndDate);
public record ContractDetailDto(int Id, int QuotationId, string QuotationNumber, string CompanyName, string Number, DateTime SignedDate, decimal Value, string Status, DateTime? StartDate, DateTime? EndDate, string? Notes, DateTime CreatedAt, DateTime UpdatedAt);
public record CreateContractRequest(int QuotationId, string Number, DateTime SignedDate, decimal Value, string Status, DateTime? StartDate, DateTime? EndDate, string? Notes);
public record UpdateContractRequest(string? Number, DateTime? SignedDate, decimal? Value, string? Status, DateTime? StartDate, DateTime? EndDate, string? Notes);

public interface IContractService
{
    Task<PagedResult<ContractListDto>> GetPagedAsync(string? search, string? status, int page, int pageSize);
    Task<ContractDetailDto?> GetByIdAsync(int id);
    Task<ContractDetailDto> CreateAsync(CreateContractRequest req);
    Task<ContractDetailDto?> UpdateAsync(int id, UpdateContractRequest req);
    Task<bool> DeleteAsync(int id);
}

public class ContractService : IContractService
{
    private readonly CrmDbContext _db;
    public ContractService(CrmDbContext db) => _db = db;

    public async Task<PagedResult<ContractListDto>> GetPagedAsync(string? search, string? status, int page, int pageSize)
    {
        var q = _db.Contracts.AsNoTracking().Include(c => c.Quotation).ThenInclude(qt => qt.Opportunity).ThenInclude(o => o.Lead).ThenInclude(l => l.Company).AsQueryable();

        if (!string.IsNullOrEmpty(search))
            q = q.Where(x => x.Number.Contains(search) || x.Quotation.Number.Contains(search));

        if (!string.IsNullOrEmpty(status))
            q = q.Where(x => x.Status == status);

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ContractListDto(
                x.Id, x.Number, x.Quotation.Number,
                x.Quotation.Opportunity.Lead.Company != null ? x.Quotation.Opportunity.Lead.Company.Name : "N/A",
                x.Value, x.Status, x.SignedDate, x.StartDate, x.EndDate))
            .ToListAsync();

        return new PagedResult<ContractListDto> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<ContractDetailDto?> GetByIdAsync(int id)
    {
        var c = await _db.Contracts.AsNoTracking()
            .Include(x => x.Quotation).ThenInclude(q => q.Opportunity).ThenInclude(o => o.Lead).ThenInclude(l => l.Company)
            .FirstOrDefaultAsync(x => x.Id == id);
        return c == null ? null : MapDetail(c);
    }

    public async Task<ContractDetailDto> CreateAsync(CreateContractRequest req)
    {
        var c = new Contract
        {
            QuotationId = req.QuotationId,
            Number = req.Number,
            SignedDate = req.SignedDate,
            Value = req.Value,
            Status = req.Status,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            Notes = req.Notes,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.Contracts.Add(c);
        await _db.SaveChangesAsync();

        var loaded = await _db.Contracts
            .Include(x => x.Quotation).ThenInclude(q => q.Opportunity).ThenInclude(o => o.Lead).ThenInclude(l => l.Company)
            .FirstAsync(x => x.Id == c.Id);
        return MapDetail(loaded);
    }

    public async Task<ContractDetailDto?> UpdateAsync(int id, UpdateContractRequest req)
    {
        var c = await _db.Contracts
            .Include(x => x.Quotation).ThenInclude(q => q.Opportunity).ThenInclude(o => o.Lead).ThenInclude(l => l.Company)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return null;

        if (req.Number != null) c.Number = req.Number;
        if (req.SignedDate.HasValue) c.SignedDate = req.SignedDate.Value;
        if (req.Value.HasValue) c.Value = req.Value.Value;
        if (req.Status != null) c.Status = req.Status;
        if (req.StartDate.HasValue) c.StartDate = req.StartDate;
        if (req.EndDate.HasValue) c.EndDate = req.EndDate;
        if (req.Notes != null) c.Notes = req.Notes;

        c.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return MapDetail(c);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var c = await _db.Contracts.FindAsync(id);
        if (c == null) return false;
        _db.Contracts.Remove(c);
        await _db.SaveChangesAsync();
        return true;
    }

    private static ContractDetailDto MapDetail(Contract c) => new(
        c.Id, c.QuotationId, c.Quotation?.Number ?? "Unknown", 
        c.Quotation?.Opportunity?.Lead?.Company?.Name ?? "N/A",
        c.Number, c.SignedDate, c.Value, c.Status, c.StartDate, c.EndDate, c.Notes, c.CreatedAt, c.UpdatedAt);
}
