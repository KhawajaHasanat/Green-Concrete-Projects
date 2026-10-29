using System.Net.Http.Json;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;

namespace CRM.Web.Services;

public class LeadApiService
{
    private readonly ApiClient _api;
    public LeadApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<LeadListDto>?> GetPagedAsync(
        LeadStage? stage = null, LeadSource? source = null,
        int? assignedToId = null, string? country = null, string? search = null,
        DateTime? date = null, DateTime? dateFrom = null, DateTime? dateTo = null,
        int page = 1, int pageSize = 25)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var q = $"api/leads?page={page}&pageSize={pageSize}";
            if (stage.HasValue)         q += $"&stage={stage}";
            if (source.HasValue)        q += $"&source={source}";
            if (assignedToId.HasValue)  q += $"&assignedToId={assignedToId}";
            if (!string.IsNullOrEmpty(country)) q += $"&country={country}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (date.HasValue)          q += $"&date={date.Value:yyyy-MM-dd}";
            if (dateFrom.HasValue)      q += $"&dateFrom={dateFrom.Value:yyyy-MM-dd}";
            if (dateTo.HasValue)        q += $"&dateTo={dateTo.Value:yyyy-MM-dd}";

            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<LeadListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<List<LeadCalendarDayDto>> GetCalendarCountsAsync(string? country = null, int? year = null, int? month = null)
    {
        try
        {
            var q = "api/leads/calendar-counts?";
            if (!string.IsNullOrEmpty(country)) q += $"country={country}&";
            if (year.HasValue)                  q += $"year={year}&";
            if (month.HasValue)                 q += $"month={month}&";

            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<List<LeadCalendarDayDto>>>(q.TrimEnd('&', '?'));
            return resp?.Data ?? [];
        }
        catch
        {
            return [];
        }
    }

    public async Task<LeadTrendDataDto?> GetTrendAsync()
    {
        try
        {
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<LeadTrendDataDto>>("api/leads/trend");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<ScraperActivitySummaryDto?> GetScraperActivityAsync(DateTime? date = null)
    {
        try
        {
            var url = "api/leads/scraper-activity";
            if (date.HasValue)
            {
                url += $"?date={date.Value:yyyy-MM-dd}";
            }
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<ScraperActivitySummaryDto>>(url);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<LeadDetailDto?> GetDetailAsync(int id)
    {
        try
        {
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<LeadDetailDto>>($"api/leads/{id}");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<LeadDetailDto?> CreateAsync(CreateLeadRequest req)
    {
        try
        {
            var r = await _api.CreateAuthorized().PostAsJsonAsync("api/leads", req);
            var result = await r.Content.ReadFromJsonAsync<ApiResult<LeadDetailDto>>();
            return result?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<LeadDetailDto?> TransitionAsync(int id, LeadStage toStage, string? notes = null)
    {
        try
        {
            var r = await _api.CreateAuthorized()
                .PostAsJsonAsync($"api/leads/{id}/transition", new { ToStage = toStage, Notes = notes });
            var result = await r.Content.ReadFromJsonAsync<ApiResult<LeadDetailDto>>();
            return result?.Data;
        }
        catch
        {
            return null;
        }
    }
}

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
    List<ActivitySummaryDto> Activities,
    List<ProjectContactDto>? ProjectContacts = null);

public record StageHistoryDto(int Id, LeadStage? From, LeadStage To, DateTime ChangedAt, string? ChangedBy, string? Notes, string Trigger);
public record ActivitySummaryDto(int Id, string Type, string Subject, DateTime? DueDate, bool IsCompleted, string? AssignedTo);
public record CreateLeadRequest(LeadSource Source, string? SourceDetail, int? CompanyId, int? ContactId, int? ProjectId, string? Notes);

public class CompanyApiService
{
    private readonly ApiClient _api;
    public CompanyApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<CompanyListDto>?> GetPagedAsync(string? search = null, string? country = null, int page = 1, int pageSize = 25)
    {
        try
        {
            var q = $"api/companies?page={page}&pageSize={pageSize}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrEmpty(country)) q += $"&country={country}";
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<CompanyListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<CompanyDetailDto?> GetDetailAsync(int id)
    {
        try
        {
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<CompanyDetailDto>>($"api/companies/{id}");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}

public record CompanyListDto(int Id, string Name, string? Country, CompanySize Size, string? Phone, DateTime CreatedAt, int LeadCount);
public record ContactSummaryDto(int Id, string Name, ContactRole Role, string? Phone, string? Email, string? Title);
public record CompanyProjectSummaryDto(int Id, string Name, ProjectType Type, ProjectStage Stage, decimal? EstimatedValue, decimal? EstimatedVolume, string? SiteRegion, string? Country, DateTime CreatedAt);
public record CompanyLeadSummaryDto(int Id, int? ProjectId, string? ProjectName, LeadStage Stage, int Score, decimal? EstimatedValue, DateTime CreatedAt);
public record CompanyDetailDto(int Id, string Name, string? CRNumber, string? VatNumber, CompanySize Size,
    string? Industry, string Country, string? City, string? Phone, string? Email, string? Website,
    bool IsExistingCustomer, DateTime CreatedAt, List<ContactSummaryDto> Contacts, List<CompanyProjectSummaryDto> Projects, List<CompanyLeadSummaryDto> Leads);

public class ContactApiService
{
    private readonly ApiClient _api;
    public ContactApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<ContactListDto>?> GetPagedAsync(int? companyId = null, string? search = null, string? country = null, int page = 1, int pageSize = 25)
    {
        try
        {
            var q = $"api/contacts?page={page}&pageSize={pageSize}";
            if (companyId.HasValue) q += $"&companyId={companyId}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrEmpty(country)) q += $"&country={country}";
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<ContactListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<ContactDetailDto?> GetDetailAsync(int id)
    {
        try
        {
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<ContactDetailDto>>($"api/contacts/{id}");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}

public record ContactListDto(int Id, int CompanyId, string CompanyName, string? Country, string Name, string? Title, ContactRole Role, string? Phone, string? Email);
public record ContactLeadSummaryDto(int Id, int? ProjectId, string? ProjectName, LeadStage Stage, int Score, decimal? EstimatedValue, string? SiteRegion, DateTime CreatedAt);
public record ContactDetailDto(
    int Id, int CompanyId, string CompanyName, string? CompanyCountry, string? CompanyCity, string? CompanyPhone,
    string? CompanyWebsite, string? CompanyIndustry, string Name, string? Title, string? Department,
    ContactRole Role, string? Phone, string? Email, string? WhatsAppNumber, bool IsPrimary,
    bool ConsentGiven, DateTime? ConsentDate, DateTime CreatedAt, DateTime UpdatedAt,
    List<ContactLeadSummaryDto> Leads);

public record CreateContactRequest(int CompanyId, string Name, ContactRole Role, string? Phone, string? Email, string? WhatsAppNumber, string? Title, bool IsPrimary);

public class ProjectApiService
{
    private readonly ApiClient _api;
    public ProjectApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<ProjectListDto>?> GetPagedAsync(string? search = null, ProjectStage? stage = null, string? country = null, int page = 1, int pageSize = 25)
    {
        try
        {
            var q = $"api/projects?page={page}&pageSize={pageSize}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (stage.HasValue) q += $"&stage={stage}";
            if (!string.IsNullOrEmpty(country)) q += $"&country={country}";
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<ProjectListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<ProjectDetailDto?> GetDetailAsync(int id)
    {
        try
        {
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<ProjectDetailDto>>($"api/projects/{id}");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}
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

public class OpportunityApiService
{
    private readonly ApiClient _api;
    public OpportunityApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<OpportunityListDto>?> GetPagedAsync(string? search = null, string? stage = null, int page = 1, int pageSize = 25)
    {
        try
        {
            var q = $"api/opportunities?page={page}&pageSize={pageSize}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrEmpty(stage)) q += $"&stage={Uri.EscapeDataString(stage)}";
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<OpportunityListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}
public record OpportunityListDto(int Id, string Name, string LeadName, string Stage, decimal? Value, decimal? Probability, DateTime? CloseDate, DateTime CreatedAt);

public class ActivityApiService
{
    private readonly ApiClient _api;
    public ActivityApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<ActivityDto>?> GetMyActivitiesAsync(int page = 1, int pageSize = 25)
    {
        try
        {
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<ActivityDto>>>($"api/activities/my?page={page}&pageSize={pageSize}");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}
public record ActivityDto(int Id, int LeadId, ActivityType Type, string Subject, string? Description, DateTime? DueDate, DateTime? CompletedDate, bool IsCompleted, int? AssignedToId, string? AssignedToName, DateTime CreatedAt);

public class QuotationApiService
{
    private readonly ApiClient _api;
    public QuotationApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<QuotationListDto>?> GetPagedAsync(string? search = null, string? status = null, int page = 1, int pageSize = 25)
    {
        try
        {
            var q = $"api/quotations?page={page}&pageSize={pageSize}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrEmpty(status)) q += $"&status={Uri.EscapeDataString(status)}";
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<QuotationListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}
public record QuotationListDto(int Id, string Number, string OpportunityName, string CompanyName, decimal TotalAmount, string Status, DateTime Date, DateTime? ValidUntil);

public class ContractApiService
{
    private readonly ApiClient _api;
    public ContractApiService(ApiClient api) => _api = api;

    public async Task<PagedResult<ContractListDto>?> GetPagedAsync(string? search = null, string? status = null, int page = 1, int pageSize = 25)
    {
        try
        {
            var q = $"api/contracts?page={page}&pageSize={pageSize}";
            if (!string.IsNullOrEmpty(search)) q += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrEmpty(status)) q += $"&status={Uri.EscapeDataString(status)}";
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<PagedResult<ContractListDto>>>(q);
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }
}
public record ContractListDto(int Id, string Number, string QuotationNumber, string CompanyName, decimal Value, string Status, DateTime SignedDate, DateTime? StartDate, DateTime? EndDate);
