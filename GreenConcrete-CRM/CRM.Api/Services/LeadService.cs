using System.Data;
using System.Globalization;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

// ── DTOs ────────────────────────────────────────────────────────────────────

public record LeadListDto(
    int Id,
    string? CompanyName,
    string? CompanyCountry,
    string? ContactName,
    string? ContactPhone,
    string? ContactTitle,
    int? ProjectId,
    string? ProjectName,
    ProjectStage? ProjectStage,
    decimal? EstimatedValue,
    string? SiteRegion,
    LeadSource Source,
    LeadStage Stage,
    int Score,
    string? AssignedTo,
    DateTime CreatedAt,
    DateTime? LastActivityAt,
    string? TenderNumber = null,
    string? ContactEmail = null);

public record LeadDetailDto(
    int Id,
    int? CompanyId,
    string? CompanyName,
    string? CompanyCountry,
    string? CompanyCity,
    string? CompanyPhone,
    string? CompanyWebsite,
    string? CompanyIndustry,
    int? ContactId,
    string? ContactName,
    string? ContactTitle,
    string? ContactPhone,
    string? ContactEmail,
    ContactRole? ContactRole,
    int? ProjectId,
    string? ProjectName,
    ProjectStage? ProjectStage,
    decimal? EstimatedValue,
    decimal? EstimatedVolume,
    string? SiteRegion,
    string? SiteAddress,
    string? ProjectDescription,
    string? TenderNumber,
    LeadSource Source,
    string? SourceDetail,
    LeadStage Stage,
    int Score,
    string? Notes,
    int? AssignedToId,
    string? AssignedToName,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? LastActivityAt,
    bool IsEscalated,
    List<StageHistoryDto> StageHistory,
    List<ActivityListDto> Activities,
    List<ProjectContactDto>? ProjectContacts = null);

public record StageHistoryDto(int Id, LeadStage? From, LeadStage To, DateTime ChangedAt, string? ChangedBy, string? Notes, string Trigger);
public record ActivityListDto(int Id, ActivityType Type, string Subject, DateTime? DueDate, bool IsCompleted, string? AssignedTo);

public record CreateLeadRequest(
    LeadSource Source, string? SourceDetail, int? CompanyId, int? ContactId, int? ProjectId, string? Notes);

public record UpdateLeadRequest(
    LeadSource? Source, string? SourceDetail, int? CompanyId, int? ContactId,
    int? ProjectId, string? Notes, int? Score);

// ── Interface ────────────────────────────────────────────────────────────────

public interface ILeadService
{
    Task<PagedResult<LeadListDto>> GetPagedAsync(
        LeadStage? stage, LeadSource? source, int? assignedToId, string? country, string? search,
        DateTime? date, DateTime? dateFrom, DateTime? dateTo, int page, int pageSize);
    Task<List<LeadCalendarDayDto>> GetCalendarCountsAsync(string? country, int? year, int? month);
    Task<LeadDetailDto?> GetDetailAsync(int id);
    Task<LeadDetailDto> CreateAsync(CreateLeadRequest req, int createdByUserId);
    Task<LeadDetailDto?> UpdateAsync(int id, UpdateLeadRequest req);
    Task<(bool Success, LeadDetailDto? Lead, string? Error)> TransitionAsync(int id, LeadStage toStage, int userId, string? notes);
    Task<(bool Success, LeadDetailDto? Lead, string? Error)> AssignAsync(int id, int assignedToId, int byUserId);
    Task<bool> DeleteAsync(int id);
    Task<LeadTrendDataDto> GetLeadTrendAsync();
    Task<ScraperActivitySummaryDto> GetScraperActivityAsync(DateTime? date = null);
}

// ── Implementation ───────────────────────────────────────────────────────────

public class LeadService : ILeadService
{
    private readonly CrmDbContext _db;
    private readonly ILogger<LeadService> _logger;
    private readonly IConfiguration _config;

    public LeadService(CrmDbContext db, ILogger<LeadService> logger, IConfiguration config)
    {
        _db     = db;
        _logger = logger;
        _config = config;
    }

    public async Task<PagedResult<LeadListDto>> GetPagedAsync(
        LeadStage? stage, LeadSource? source, int? assignedToId, string? country, string? search,
        DateTime? date, DateTime? dateFrom, DateTime? dateTo, int page, int pageSize)
    {
        var q = _db.Leads
            .AsNoTracking()
            .Include(l => l.Company)
            .Include(l => l.Contact)
            .Include(l => l.Project)
            .Include(l => l.AssignedTo)
            .AsQueryable();

        if (stage.HasValue)        q = q.Where(l => l.Stage == stage.Value);
        if (source.HasValue)       q = q.Where(l => l.Source == source.Value);
        if (assignedToId.HasValue) q = q.Where(l => l.AssignedToId == assignedToId.Value);

        if (date.HasValue)
        {
            var target = date.Value.Date;
            var next = target.AddDays(1);
            q = q.Where(l => l.CreatedAt >= target && l.CreatedAt < next);
        }
        else
        {
            if (dateFrom.HasValue)
            {
                var from = dateFrom.Value.Date;
                q = q.Where(l => l.CreatedAt >= from);
            }
            if (dateTo.HasValue)
            {
                var to = dateTo.Value.Date.AddDays(1);
                q = q.Where(l => l.CreatedAt < to);
            }
        }

        if (!string.IsNullOrWhiteSpace(country))
        {
            var cUpper = country.Trim().ToUpper();
            if (cUpper == "SA" || cUpper == "KSA")
            {
                q = q.Where(l => (l.Project != null && (l.Project.Country == "SA" || l.Project.Country == "KSA" || l.Project.Country == "Saudi Arabia")) ||
                                 (l.Project == null && l.Company != null && (l.Company.Country == "SA" || l.Company.Country == "KSA")) ||
                                 (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(SA)")));
            }
            else if (cUpper == "AE" || cUpper == "UAE")
            {
                q = q.Where(l => (l.Project != null && (l.Project.Country == "AE" || l.Project.Country == "UAE" || l.Project.Country == "United Arab Emirates")) ||
                                 (l.Project == null && l.Company != null && (l.Company.Country == "AE" || l.Company.Country == "UAE")) ||
                                 (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(AE)")));
            }
            else if (cUpper == "EG" || cUpper == "EGY")
            {
                q = q.Where(l => (l.Project != null && (l.Project.Country == "EG" || l.Project.Country == "EGY" || l.Project.Country == "Egypt")) ||
                                 (l.Project == null && l.Company != null && (l.Company.Country == "EG" || l.Company.Country == "EGY")) ||
                                 (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(EG)")));
            }
            else
            {
                q = q.Where(l => (l.Project != null && l.Project.Country == cUpper) ||
                                 (l.Project == null && l.Company != null && l.Company.Country == cUpper));
            }
        }
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(l =>
                (l.Company != null && l.Company.Name.Contains(search)) ||
                (l.Contact != null && l.Contact.Name.Contains(search)) ||
                (l.Project != null && l.Project.Name.Contains(search)) ||
                (l.Notes != null && l.Notes.Contains(search)) ||
                (l.SourceDetail != null && l.SourceDetail.Contains(search)));

        var total = await q.CountAsync();
        var items = await q
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new LeadListDto(
                l.Id,
                l.Company != null ? l.Company.Name : null,
                l.Project != null && !string.IsNullOrEmpty(l.Project.Country) ? l.Project.Country : (l.Company != null ? l.Company.Country : null),
                l.Contact != null ? l.Contact.Name : null,
                l.Contact != null ? l.Contact.Phone : null,
                l.Contact != null ? l.Contact.Title : null,
                l.ProjectId,
                l.Project != null ? l.Project.Name : null,
                l.Project != null ? l.Project.Stage : null,
                l.Project != null ? l.Project.EstimatedValue : null,
                l.Project != null ? l.Project.SiteRegion : null,
                l.Source, l.Stage, l.Score,
                l.AssignedTo != null ? l.AssignedTo.FullName : null,
                l.CreatedAt, l.LastActivityAt,
                l.Project != null ? l.Project.TenderNumber : l.SourceDetail,
                l.Contact != null ? l.Contact.Email : null))
            .ToListAsync();

        return new PagedResult<LeadListDto>
        {
            Items      = items,
            TotalCount = total,
            Page       = page,
            PageSize   = pageSize
        };
    }

    public async Task<List<LeadCalendarDayDto>> GetCalendarCountsAsync(string? country, int? year, int? month)
    {
        var q = _db.Leads
            .AsNoTracking()
            .Include(l => l.Project)
            .Include(l => l.Company)
            .AsQueryable();

        if (year.HasValue && year.Value > 2000)
            q = q.Where(l => l.CreatedAt.Year == year.Value);

        if (month.HasValue && month.Value >= 1 && month.Value <= 12)
            q = q.Where(l => l.CreatedAt.Month == month.Value);

        if (!string.IsNullOrWhiteSpace(country))
        {
            var cUpper = country.Trim().ToUpper();
            if (cUpper == "SA" || cUpper == "KSA")
            {
                q = q.Where(l => (l.Project != null && (l.Project.Country == "SA" || l.Project.Country == "KSA" || l.Project.Country == "Saudi Arabia")) ||
                                 (l.Project == null && l.Company != null && (l.Company.Country == "SA" || l.Company.Country == "KSA")) ||
                                 (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(SA)")));
            }
            else if (cUpper == "AE" || cUpper == "UAE")
            {
                q = q.Where(l => (l.Project != null && (l.Project.Country == "AE" || l.Project.Country == "UAE" || l.Project.Country == "United Arab Emirates")) ||
                                 (l.Project == null && l.Company != null && (l.Company.Country == "AE" || l.Company.Country == "UAE")) ||
                                 (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(AE)")));
            }
            else if (cUpper == "EG" || cUpper == "EGY")
            {
                q = q.Where(l => (l.Project != null && (l.Project.Country == "EG" || l.Project.Country == "EGY" || l.Project.Country == "Egypt")) ||
                                 (l.Project == null && l.Company != null && (l.Company.Country == "EG" || l.Company.Country == "EGY")) ||
                                 (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(EG)")));
            }
            else
            {
                q = q.Where(l => (l.Project != null && l.Project.Country == cUpper) ||
                                 (l.Project == null && l.Company != null && l.Company.Country == cUpper));
            }
        }

        var grouped = await q
            .GroupBy(l => l.CreatedAt.Date)
            .Select(g => new
            {
                Date = g.Key,
                Total = g.Count(),
                SA = g.Count(l => (l.Project != null && (l.Project.Country == "SA" || l.Project.Country == "KSA" || l.Project.Country == "Saudi Arabia")) ||
                                  (l.Project == null && l.Company != null && (l.Company.Country == "SA" || l.Company.Country == "KSA")) ||
                                  (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(SA)"))),
                AE = g.Count(l => (l.Project != null && (l.Project.Country == "AE" || l.Project.Country == "UAE" || l.Project.Country == "United Arab Emirates")) ||
                                  (l.Project == null && l.Company != null && (l.Company.Country == "AE" || l.Company.Country == "UAE")) ||
                                  (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(AE)"))),
                EG = g.Count(l => (l.Project != null && (l.Project.Country == "EG" || l.Project.Country == "EGY" || l.Project.Country == "Egypt")) ||
                                  (l.Project == null && l.Company != null && (l.Company.Country == "EG" || l.Company.Country == "EGY")) ||
                                  (l.Project == null && l.Company == null && l.SourceDetail != null && l.SourceDetail.Contains("(EG)")))
            })
            .OrderByDescending(x => x.Date)
            .ToListAsync();

        return grouped.Select(x => new LeadCalendarDayDto(
            x.Date,
            x.Total,
            x.SA,
            x.AE,
            x.EG,
            Math.Max(0, x.Total - (x.SA + x.AE + x.EG))
        )).ToList();
    }

    public async Task<LeadDetailDto?> GetDetailAsync(int id)
    {
        var l = await _db.Leads
            .AsNoTracking()
            .Include(x => x.Company)
            .Include(x => x.Contact)
            .Include(x => x.Project)
            .Include(x => x.AssignedTo)
            .Include(x => x.StageHistory)
            .Include(x => x.Activities).ThenInclude(a => a.AssignedTo)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (l is null) return null;

        var tenderNumber = l.Project?.TenderNumber ?? l.Contact?.TenderNumber;
        var companyId = l.CompanyId;
        var contactId = l.ContactId;

        List<ProjectContactDto> projectContacts = new();
        try
        {
            var query = _db.Contacts.AsNoTracking().AsQueryable();
            if (!string.IsNullOrEmpty(tenderNumber) && companyId.HasValue)
            {
                query = query.Where(c => c.TenderNumber == tenderNumber || c.CompanyId == companyId.Value);
            }
            else if (!string.IsNullOrEmpty(tenderNumber))
            {
                query = query.Where(c => c.TenderNumber == tenderNumber);
            }
            else if (companyId.HasValue)
            {
                query = query.Where(c => c.CompanyId == companyId.Value);
            }
            else if (contactId.HasValue)
            {
                query = query.Where(c => c.Id == contactId.Value);
            }

            var rawContacts = await query.ToListAsync();

            projectContacts = rawContacts
                .OrderByDescending(c => c.Id == contactId)
                .ThenByDescending(c => !string.IsNullOrEmpty(c.Email))
                .ThenByDescending(c => !string.IsNullOrEmpty(c.Phone))
                .Select(c => new ProjectContactDto(
                    c.Id,
                    c.Name,
                    c.Role,
                    c.Phone,
                    c.Email,
                    c.Title
                ))
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load project contacts for lead {LeadId}", id);
        }

        return MapDetail(l, projectContacts);
    }

    public async Task<LeadDetailDto> CreateAsync(CreateLeadRequest req, int createdByUserId)
    {
        var lead = new Lead
        {
            Source       = req.Source,
            SourceDetail = req.SourceDetail,
            CompanyId    = req.CompanyId,
            ContactId    = req.ContactId,
            ProjectId    = req.ProjectId,
            Notes        = req.Notes,
            Stage        = LeadStage.New
        };

        _db.Leads.Add(lead);
        await _db.SaveChangesAsync();

        // First stage history entry
        _db.LeadStageHistories.Add(new LeadStageHistory
        {
            LeadId          = lead.Id,
            FromStage       = null,
            ToStage         = LeadStage.New,
            ChangedAt       = DateTime.UtcNow,
            ChangedByUserId = createdByUserId,
            Trigger         = "Manual",
            Notes           = "Lead created"
        });
        await _db.SaveChangesAsync();

        _logger.LogInformation("Lead {LeadId} created by user {UserId}", lead.Id, createdByUserId);
        return (await GetDetailAsync(lead.Id))!;
    }

    public async Task<LeadDetailDto?> UpdateAsync(int id, UpdateLeadRequest req)
    {
        var lead = await _db.Leads.FindAsync(id);
        if (lead is null) return null;

        if (req.Source.HasValue)      lead.Source       = req.Source.Value;
        if (req.SourceDetail != null) lead.SourceDetail = req.SourceDetail;
        if (req.CompanyId.HasValue)   lead.CompanyId     = req.CompanyId;
        if (req.ContactId.HasValue)   lead.ContactId     = req.ContactId;
        if (req.ProjectId.HasValue)   lead.ProjectId     = req.ProjectId;
        if (req.Notes     != null)    lead.Notes         = req.Notes;
        if (req.Score.HasValue)       lead.Score         = req.Score.Value;
        lead.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return await GetDetailAsync(id);
    }

    public async Task<(bool Success, LeadDetailDto? Lead, string? Error)> TransitionAsync(
        int id, LeadStage toStage, int userId, string? notes)
    {
        var lead = await _db.Leads.FindAsync(id);
        if (lead is null) return (false, null, $"Lead {id} not found.");

        var fromStage = lead.Stage;
        lead.Stage     = toStage;
        lead.UpdatedAt = DateTime.UtcNow;

        _db.LeadStageHistories.Add(new LeadStageHistory
        {
            LeadId          = lead.Id,
            FromStage       = fromStage,
            ToStage         = toStage,
            ChangedAt       = DateTime.UtcNow,
            ChangedByUserId = userId,
            Trigger         = "Manual",
            Notes           = notes
        });

        await _db.SaveChangesAsync();
        _logger.LogInformation("Lead {LeadId} transitioned {From}→{To} by {UserId}", id, fromStage, toStage, userId);
        return (true, await GetDetailAsync(id), null);
    }

    public async Task<(bool Success, LeadDetailDto? Lead, string? Error)> AssignAsync(
        int id, int assignedToId, int byUserId)
    {
        var lead = await _db.Leads.FindAsync(id);
        if (lead is null) return (false, null, $"Lead {id} not found.");

        var userExists = await _db.AppUsers.AnyAsync(u => u.Id == assignedToId && u.IsActive);
        if (!userExists) return (false, null, $"User {assignedToId} not found or inactive.");

        lead.AssignedToId  = assignedToId;
        lead.UpdatedAt     = DateTime.UtcNow;

        if (lead.Stage == LeadStage.New || lead.Stage == LeadStage.Qualifying)
        {
            var fromStage = lead.Stage;
            lead.Stage = LeadStage.Assigned;
            _db.LeadStageHistories.Add(new LeadStageHistory
            {
                LeadId          = lead.Id,
                FromStage       = fromStage,
                ToStage         = LeadStage.Assigned,
                ChangedAt       = DateTime.UtcNow,
                ChangedByUserId = byUserId,
                Trigger         = "Manual",
                Notes           = $"Assigned to user {assignedToId}"
            });
        }

        await _db.SaveChangesAsync();
        return (true, await GetDetailAsync(id), null);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var lead = await _db.Leads.FindAsync(id);
        if (lead is null) return false;
        _db.Leads.Remove(lead);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<LeadTrendDataDto> GetLeadTrendAsync()
    {
        var result = new LeadTrendDataDto();
        var conn = _db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }

        // 1. Get max date in Leads to determine last 12 months window
        DateTime maxDate = DateTime.Today;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT ISNULL(MAX(CreatedAt), GETDATE()) FROM Leads";
            var scalar = await cmd.ExecuteScalarAsync();
            if (scalar != null && scalar != DBNull.Value)
            {
                maxDate = Convert.ToDateTime(scalar);
            }
        }

        // Generate 12 months ending at maxDate
        var monthKeys = new List<(int Year, int Month, string ShortName, string FullName)>();
        var startMonth = new DateTime(maxDate.Year, maxDate.Month, 1).AddMonths(-11);
        for (int i = 0; i < 12; i++)
        {
            var d = startMonth.AddMonths(i);
            monthKeys.Add((d.Year, d.Month, d.ToString("MMM", CultureInfo.InvariantCulture), d.ToString("MMM yyyy", CultureInfo.InvariantCulture)));
            result.Months.Add(d.ToString("MMM", CultureInfo.InvariantCulture));
            result.FullMonths.Add(d.ToString("MMM yyyy", CultureInfo.InvariantCulture));
        }

        var countries = new[] { "ALL", "SA", "AE", "EG", "IQ", "JO", "LB", "SY" };
        foreach (var c in countries)
        {
            result.SeriesByCountry[c] = Enumerable.Repeat(0, 12).ToList();
            result.TotalByCountry[c] = 0;
        }

        // 2. Query monthly counts grouped by Year, Month, Country
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT 
                    YEAR(l.CreatedAt) as [Year], 
                    MONTH(l.CreatedAt) as [Month], 
                    COALESCE(p.Country, c.Country, 'Other') as [Country], 
                    COUNT(*) as [Count]
                FROM Leads l
                LEFT JOIN Projects p ON l.ProjectId = p.Id
                LEFT JOIN Companies c ON l.CompanyId = c.Id
                WHERE l.CreatedAt >= @StartDate
                GROUP BY YEAR(l.CreatedAt), MONTH(l.CreatedAt), COALESCE(p.Country, c.Country, 'Other')
                ORDER BY [Year], [Month]";
            
            var param = cmd.CreateParameter();
            param.ParameterName = "@StartDate";
            param.Value = startMonth;
            cmd.Parameters.Add(param);

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var y = reader.GetInt32(0);
                var m = reader.GetInt32(1);
                var rawCountry = (reader.IsDBNull(2) ? "OTHER" : reader.GetString(2))?.Trim().ToUpper() ?? "OTHER";
                var count = reader.GetInt32(3);

                var code = rawCountry switch
                {
                    "SA" or "KSA" or "SAUDI ARABIA" => "SA",
                    "AE" or "UAE" or "UNITED ARAB EMIRATES" => "AE",
                    "EG" or "EGY" or "EGYPT" => "EG",
                    "IQ" or "IRAQ" => "IQ",
                    "JO" or "JORDAN" => "JO",
                    "LB" or "LEBANON" => "LB",
                    "SY" or "SYRIA" => "SY",
                    _ => "OTHER"
                };

                var idx = monthKeys.FindIndex(mk => mk.Year == y && mk.Month == m);
                if (idx >= 0)
                {
                    result.SeriesByCountry["ALL"][idx] += count;
                    result.TotalByCountry["ALL"] += count;

                    if (result.SeriesByCountry.ContainsKey(code))
                    {
                        result.SeriesByCountry[code][idx] += count;
                        result.TotalByCountry[code] += count;
                    }
                }
            }
        }

        // 3. Query all-time totals by country
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT 
                    COALESCE(p.Country, c.Country, 'Other') as [Country], 
                    COUNT(*) as [Count]
                FROM Leads l
                LEFT JOIN Projects p ON l.ProjectId = p.Id
                LEFT JOIN Companies c ON l.CompanyId = c.Id
                GROUP BY COALESCE(p.Country, c.Country, 'Other')
                ORDER BY [Count] DESC";

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var rawCountry = (reader.IsDBNull(0) ? "OTHER" : reader.GetString(0))?.Trim().ToUpper() ?? "OTHER";
                var count = reader.GetInt32(1);
                var code = rawCountry switch
                {
                    "SA" or "KSA" or "SAUDI ARABIA" => "SA",
                    "AE" or "UAE" or "UNITED ARAB EMIRATES" => "AE",
                    "EG" or "EGY" or "EGYPT" => "EG",
                    "IQ" or "IRAQ" => "IQ",
                    "JO" or "JORDAN" => "JO",
                    "LB" or "LEBANON" => "LB",
                    "SY" or "SYRIA" => "SY",
                    _ => rawCountry
                };
                if (!result.AllTimeByCountry.ContainsKey(code))
                    result.AllTimeByCountry[code] = 0;
                result.AllTimeByCountry[code] += count;
            }
        }

        // 4. Per-country month-over-month stats for KPI cards
        var thisMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var lastMonth = thisMonth.AddMonths(-1);
        var nextMonth = thisMonth.AddMonths(1);

        // Initialize ALL and known country keys
        var momKeys = new[] { "ALL", "SA", "AE", "EG", "IQ", "JO", "LB", "SY" };
        foreach (var k in momKeys)
        {
            result.CurrentMonthLeads[k]         = 0;
            result.PreviousMonthLeads[k]        = 0;
            result.CurrentMonthQualified[k]     = 0;
            result.PreviousMonthQualified[k]    = 0;
            result.CurrentMonthOpportunities[k] = 0;
            result.PreviousMonthOpportunities[k]= 0;
            result.CurrentMonthWon[k]           = 0;
            result.PreviousMonthWon[k]          = 0;
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT
                    COALESCE(p.Country, c.Country, 'OTHER') AS [Country],
                    SUM(CASE WHEN l.CreatedAt >= @ThisMonth AND l.CreatedAt < @NextMonth THEN 1 ELSE 0 END) AS CurLeads,
                    SUM(CASE WHEN l.CreatedAt >= @LastMonth AND l.CreatedAt < @ThisMonth THEN 1 ELSE 0 END) AS PrevLeads,
                    SUM(CASE WHEN l.CreatedAt >= @ThisMonth AND l.CreatedAt < @NextMonth AND l.Stage >= 2 THEN 1 ELSE 0 END) AS CurQual,
                    SUM(CASE WHEN l.CreatedAt >= @LastMonth AND l.CreatedAt < @ThisMonth AND l.Stage >= 2 THEN 1 ELSE 0 END) AS PrevQual,
                    SUM(CASE WHEN l.CreatedAt >= @ThisMonth AND l.CreatedAt < @NextMonth AND l.Stage >= 3 THEN 1 ELSE 0 END) AS CurOpp,
                    SUM(CASE WHEN l.CreatedAt >= @LastMonth AND l.CreatedAt < @ThisMonth AND l.Stage >= 3 THEN 1 ELSE 0 END) AS PrevOpp,
                    SUM(CASE WHEN l.CreatedAt >= @ThisMonth AND l.CreatedAt < @NextMonth AND l.Stage = 5 THEN 1 ELSE 0 END) AS CurWon,
                    SUM(CASE WHEN l.CreatedAt >= @LastMonth AND l.CreatedAt < @ThisMonth AND l.Stage = 5 THEN 1 ELSE 0 END) AS PrevWon
                FROM Leads l
                LEFT JOIN Projects p ON l.ProjectId = p.Id
                LEFT JOIN Companies c ON l.CompanyId = c.Id
                GROUP BY COALESCE(p.Country, c.Country, 'OTHER')";

            void AddP(string name, DateTime val)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = name;
                p.Value = val;
                cmd.Parameters.Add(p);
            }
            AddP("@ThisMonth", thisMonth);
            AddP("@LastMonth", lastMonth);
            AddP("@NextMonth", nextMonth);

            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var raw = (r.IsDBNull(0) ? "OTHER" : r.GetString(0))?.Trim().ToUpper() ?? "OTHER";
                var code = raw switch
                {
                    "SA" or "KSA" or "SAUDI ARABIA"          => "SA",
                    "AE" or "UAE" or "UNITED ARAB EMIRATES"  => "AE",
                    "EG" or "EGY" or "EGYPT"                 => "EG",
                    "IQ" or "IRAQ"                           => "IQ",
                    "JO" or "JORDAN"                         => "JO",
                    "LB" or "LEBANON"                        => "LB",
                    "SY" or "SYRIA"                          => "SY",
                    _                                        => "OTHER"
                };

                int curL  = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                int prevL = r.IsDBNull(2) ? 0 : r.GetInt32(2);
                int curQ  = r.IsDBNull(3) ? 0 : r.GetInt32(3);
                int prevQ = r.IsDBNull(4) ? 0 : r.GetInt32(4);
                int curO  = r.IsDBNull(5) ? 0 : r.GetInt32(5);
                int prevO = r.IsDBNull(6) ? 0 : r.GetInt32(6);
                int curW  = r.IsDBNull(7) ? 0 : r.GetInt32(7);
                int prevW = r.IsDBNull(8) ? 0 : r.GetInt32(8);

                // Per-country bucket (skip OTHER from per-country dicts)
                if (code != "OTHER")
                {
                    result.CurrentMonthLeads[code]         += curL;
                    result.PreviousMonthLeads[code]        += prevL;
                    result.CurrentMonthQualified[code]     += curQ;
                    result.PreviousMonthQualified[code]    += prevQ;
                    result.CurrentMonthOpportunities[code] += curO;
                    result.PreviousMonthOpportunities[code]+= prevO;
                    result.CurrentMonthWon[code]           += curW;
                    result.PreviousMonthWon[code]          += prevW;
                }

                // ALL = sum of all rows (including OTHER)
                result.CurrentMonthLeads["ALL"]         += curL;
                result.PreviousMonthLeads["ALL"]        += prevL;
                result.CurrentMonthQualified["ALL"]     += curQ;
                result.PreviousMonthQualified["ALL"]    += prevQ;
                result.CurrentMonthOpportunities["ALL"] += curO;
                result.PreviousMonthOpportunities["ALL"]+= prevO;
                result.CurrentMonthWon["ALL"]           += curW;
                result.PreviousMonthWon["ALL"]          += prevW;
            }
        }

        return result;
    }


    public async Task<ScraperActivitySummaryDto> GetScraperActivityAsync(DateTime? date = null)
    {
        var targetDate = (date ?? DateTime.Today).Date;
        var result = new ScraperActivitySummaryDto
        {
            PlatformName = "MEED Projects Platform",
            SelectedDate = targetDate,
            SelectedDateDisplay = targetDate == DateTime.Today ? $"Today ({targetDate:MMM dd, yyyy})" : targetDate.ToString("MMM dd, yyyy"),
            Countries = new(),
            RecentDays = new()
        };

        var meedConnStr = _config.GetConnectionString("MeedRunnerDb") 
            ?? _config.GetConnectionString("MeedRunnerDb_Server")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=MeedRunner;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";

        try
        {
            using var conn = new Microsoft.Data.SqlClient.SqlConnection(meedConnStr);
            await conn.OpenAsync();

            // 1. Total All-Time and Last Scraped Timestamp
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*), MAX(LastScrapedAt) FROM Meed_Projects";
                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    result.AllTimeTotal = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
                    result.LastScrapedAt = reader.IsDBNull(1) ? null : reader.GetDateTime(1);
                }
            }

            // 2. Selected Date Breakdown by Country (grouping by MEED update date with fallback)
            var rawCountryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT Country, COUNT(*) as Cnt
                    FROM Meed_Projects
                    WHERE COALESCE(TRY_CONVERT(DATE, LastUpdatedOn, 103), CAST(COALESCE(LastScrapedAt, FirstDiscoveredAt) as DATE)) = @TargetDate
                    GROUP BY Country
                    ORDER BY Cnt DESC";
                cmd.Parameters.Add(new Microsoft.Data.SqlClient.SqlParameter("@TargetDate", targetDate));
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var cName = reader.IsDBNull(0) ? "Unknown" : reader.GetString(0);
                    var cnt = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
                    rawCountryCounts[cName] = cnt;
                }
            }

            int dateTotal = rawCountryCounts.Values.Sum();
            result.SelectedDateTotal = dateTotal;

            // Map and group into normalized countries
            var countryAggregates = new Dictionary<string, (string Name, string Flag, string Color, int Count)>();
            foreach (var (rawName, cnt) in rawCountryCounts)
            {
                var (code, name, flag, color) = NormalizeScraperCountry(rawName);
                if (countryAggregates.TryGetValue(code, out var existing))
                {
                    countryAggregates[code] = (existing.Name, existing.Flag, existing.Color, existing.Count + cnt);
                }
                else
                {
                    countryAggregates[code] = (name, flag, color, cnt);
                }
            }

            result.Countries = countryAggregates
                .OrderByDescending(x => x.Value.Count)
                .Select(x => new ScraperCountryCountDto
                {
                    CountryCode = x.Key,
                    CountryName = x.Value.Name,
                    Flag = x.Value.Flag,
                    Color = x.Value.Color,
                    Count = x.Value.Count,
                    Percentage = dateTotal > 0 ? Math.Round((double)x.Value.Count / dateTotal * 100.0, 1) : 0.0
                })
                .ToList();

            // 3. Recent Active Scraping Days for fast timeline switching (by MEED update date)
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT TOP 8
                        COALESCE(TRY_CONVERT(DATE, LastUpdatedOn, 103), CAST(COALESCE(LastScrapedAt, FirstDiscoveredAt) as DATE)) as ScrapeDate,
                        COUNT(*) as TotalCount,
                        COUNT(DISTINCT Country) as CountryCount
                    FROM Meed_Projects
                    WHERE (LastUpdatedOn IS NOT NULL AND LastUpdatedOn <> '') 
                       OR LastScrapedAt IS NOT NULL 
                       OR FirstDiscoveredAt IS NOT NULL
                    GROUP BY COALESCE(TRY_CONVERT(DATE, LastUpdatedOn, 103), CAST(COALESCE(LastScrapedAt, FirstDiscoveredAt) as DATE))
                    HAVING COALESCE(TRY_CONVERT(DATE, LastUpdatedOn, 103), CAST(COALESCE(LastScrapedAt, FirstDiscoveredAt) as DATE)) IS NOT NULL
                    ORDER BY ScrapeDate DESC";
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var sDate = reader.GetDateTime(0);
                    var tot = reader.GetInt32(1);
                    var cTot = reader.GetInt32(2);
                    result.RecentDays.Add(new ScraperDailySummaryDto
                    {
                        Date = sDate,
                        DateDisplay = sDate.Date == DateTime.Today ? "Today" : sDate.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : sDate.ToString("MMM dd"),
                        TotalCount = tot,
                        CountryCount = cTot,
                        IsSelected = sDate.Date == targetDate
                    });
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load scraper activity from MeedRunner database");
        }

        return result;
    }

    private static (string Code, string Name, string Flag, string Color) NormalizeScraperCountry(string? raw)
    {
        var c = (raw ?? "").Trim();
        if (c.Equals("Saudi Arabia", StringComparison.OrdinalIgnoreCase) || c.Equals("KSA", StringComparison.OrdinalIgnoreCase) || c.Equals("SA", StringComparison.OrdinalIgnoreCase))
            return ("SA", "Saudi Arabia", "🇸🇦", "#10b981");
        if (c.Equals("UAE", StringComparison.OrdinalIgnoreCase) || c.Equals("United Arab Emirates", StringComparison.OrdinalIgnoreCase) || c.Equals("AE", StringComparison.OrdinalIgnoreCase))
            return ("AE", "UAE", "🇦🇪", "#3b82f6");
        if (c.Equals("Egypt", StringComparison.OrdinalIgnoreCase) || c.Equals("EG", StringComparison.OrdinalIgnoreCase))
            return ("EG", "Egypt", "🇪🇬", "#f59e0b");
        if (c.Equals("Iraq", StringComparison.OrdinalIgnoreCase) || c.Equals("IQ", StringComparison.OrdinalIgnoreCase))
            return ("IQ", "Iraq", "🇮🇶", "#06b6d4");
        if (c.Equals("Jordan", StringComparison.OrdinalIgnoreCase) || c.Equals("JO", StringComparison.OrdinalIgnoreCase))
            return ("JO", "Jordan", "🇯🇴", "#8b5cf6");
        if (c.Equals("Lebanon", StringComparison.OrdinalIgnoreCase) || c.Equals("LB", StringComparison.OrdinalIgnoreCase))
            return ("LB", "Lebanon", "🇱🇧", "#ec4899");
        if (c.Equals("Syria", StringComparison.OrdinalIgnoreCase) || c.Equals("SY", StringComparison.OrdinalIgnoreCase))
            return ("SY", "Syria", "🇸🇾", "#f97316");
        return ("OTHER", c.Length > 20 ? "Other Regions" : c, "🌐", "#64748b");
    }

    private static LeadDetailDto MapDetail(Lead l, List<ProjectContactDto>? projectContacts = null) => new(
        l.Id,
        l.CompanyId,  l.Company?.Name, l.Company?.Country, l.Company?.City, l.Company?.Phone, l.Company?.Website, l.Company?.Industry,
        l.ContactId,  l.Contact?.Name, l.Contact?.Title, l.Contact?.Phone, l.Contact?.Email, l.Contact?.Role,
        l.ProjectId,  l.Project?.Name, l.Project?.Stage, l.Project?.EstimatedValue, l.Project?.EstimatedVolume, l.Project?.SiteRegion, l.Project?.SiteAddress, l.Project?.Description, l.Project?.TenderNumber,
        l.Source,     l.SourceDetail,
        l.Stage,      l.Score,         l.Notes,
        l.AssignedToId, l.AssignedTo?.FullName,
        l.CreatedAt,  l.UpdatedAt,     l.LastActivityAt,  l.IsEscalated,
        l.StageHistory.OrderByDescending(h => h.ChangedAt).Select(h => new StageHistoryDto(
            h.Id, h.FromStage, h.ToStage, h.ChangedAt, null, h.Notes, h.Trigger)).ToList(),
        l.Activities.OrderByDescending(a => a.CreatedAt).Select(a => new ActivityListDto(
            a.Id, a.Type, a.Subject, a.DueDate, a.IsCompleted, a.AssignedTo?.FullName)).ToList(),
        projectContacts ?? new());
}
