using System.Data;
using CRM.Shared.DTOs;
using Dapper;
using Microsoft.Data.SqlClient;

namespace CRM.Web.Services;

public class MarketIntelligenceService
{
    private readonly string _meedConnStr;
    private readonly string _crmConnStr;
    private readonly ILogger<MarketIntelligenceService> _logger;

    public MarketIntelligenceService(IConfiguration config, ILogger<MarketIntelligenceService> logger)
    {
        _logger = logger;
        _meedConnStr = config.GetConnectionString("MeedRunnerDb")
            ?? config.GetConnectionString("MeedRunnerDb_Server")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=MeedRunner;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";

        _crmConnStr = config.GetConnectionString("CrmDb")
            ?? config.GetConnectionString("CrmDb_Server")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=CRMLeads;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";
    }

    private static string NormalizeCountry(string? country)
    {
        if (string.IsNullOrWhiteSpace(country) || country.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            return "ALL";
        var c = country.Trim().ToUpper();
        if (c is "SA" or "KSA" or "SAUDI" or "SAUDI ARABIA") return "KSA";
        if (c is "AE" or "UAE" or "EMIRATES" or "UNITED ARAB EMIRATES") return "UAE";
        if (c is "EG" or "EGY" or "EGYPT") return "EGY";
        return c;
    }

    public async Task<MarketIntelligenceSummaryDto?> GetSummaryAsync(string? country)
    {
        try
        {
            var normCountry = NormalizeCountry(country);
            using var conn = new SqlConnection(_meedConnStr);
            await conn.OpenAsync();

            var row = await conn.QueryFirstOrDefaultAsync<MarketIntelligenceSummaryDto>(
                "sp_GetMarketIntelligenceSummary",
                new { Country = normCountry },
                commandType: CommandType.StoredProcedure
            );

            return row ?? new MarketIntelligenceSummaryDto();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching Market Intelligence summary for country {Country}", country);
            return new MarketIntelligenceSummaryDto();
        }
    }

    public async Task<PagedResult<MarketIntelligenceProjectDto>> GetProjectsAsync(
        string? country, 
        bool isListed, 
        string? roleFilter, 
        string? search, 
        int page = 1, 
        int pageSize = 25)
    {
        try
        {
            var normCountry = NormalizeCountry(country);
            using var conn = new SqlConnection(_meedConnStr);
            await conn.OpenAsync();

            var p = new DynamicParameters();
            p.Add("@Country", normCountry);
            p.Add("@IsListed", isListed ? 1 : 0);
            p.Add("@RoleFilter", string.IsNullOrWhiteSpace(roleFilter) || roleFilter == "ALL" ? null : roleFilter);
            p.Add("@Search", string.IsNullOrWhiteSpace(search) ? null : search.Trim());
            p.Add("@PageNumber", Math.Max(1, page));
            p.Add("@PageSize", Math.Max(5, pageSize));

            var rows = (await conn.QueryAsync<MarketIntelligenceProjectDto>(
                "sp_GetMarketIntelligenceProjects",
                p,
                commandType: CommandType.StoredProcedure
            )).ToList();

            var total = rows.FirstOrDefault()?.TotalRecords ?? 0;

            return new PagedResult<MarketIntelligenceProjectDto>
            {
                Items = rows,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error querying Market Intelligence projects");
            return new PagedResult<MarketIntelligenceProjectDto> { Page = page, PageSize = pageSize };
        }
    }

    public async Task<PagedResult<MarketIntelligenceClientMatrixDto>> GetClientMatrixAsync(
        string? country, 
        string? search, 
        int page = 1, 
        int pageSize = 25)
    {
        try
        {
            var normCountry = NormalizeCountry(country);
            using var conn = new SqlConnection(_meedConnStr);
            await conn.OpenAsync();

            var p = new DynamicParameters();
            p.Add("@Country", normCountry);
            p.Add("@Search", string.IsNullOrWhiteSpace(search) ? null : search.Trim());
            p.Add("@PageNumber", Math.Max(1, page));
            p.Add("@PageSize", Math.Max(5, pageSize));

            var rows = (await conn.QueryAsync<MarketIntelligenceClientMatrixDto>(
                "sp_GetMarketIntelligenceClientMatrix",
                p,
                commandType: CommandType.StoredProcedure
            )).ToList();

            var total = rows.FirstOrDefault()?.TotalRecords ?? 0;

            return new PagedResult<MarketIntelligenceClientMatrixDto>
            {
                Items = rows,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error querying Market Intelligence client matrix");
            return new PagedResult<MarketIntelligenceClientMatrixDto> { Page = page, PageSize = pageSize };
        }
    }

    public async Task<List<MarketIntelligenceProjectDto>> GetProjectsForExportAsync(
        string? country, 
        bool isListed, 
        string? roleFilter, 
        string? search)
    {
        var result = await GetProjectsAsync(country, isListed, roleFilter, search, 1, 5000);
        return result.Items;
    }

    public async Task<bool> ConvertToCrmLeadAsync(long meedProjectId, string customerCode, string? customNotes = null)
    {
        try
        {
            using var meedConn = new SqlConnection(_meedConnStr);
            await meedConn.OpenAsync();

            var p = await meedConn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT * FROM Meed_Projects WHERE MeedProjectId = @Id",
                new { Id = meedProjectId }
            );

            if (p == null) return false;

            using var crmConn = new SqlConnection(_crmConnStr);
            await crmConn.OpenAsync();

            var tenderRef = $"MEED-{meedProjectId}";
            var existingProjId = await crmConn.ExecuteScalarAsync<int?>(
                "SELECT Id FROM Projects WHERE TenderNumber = @Tender",
                new { Tender = tenderRef }
            );

            int projId;
            if (!existingProjId.HasValue)
            {
                var defaultCompId = await crmConn.ExecuteScalarAsync<int>("SELECT TOP 1 Id FROM Companies ORDER BY Id ASC");
                var countryCode = NormalizeCountry((string)p.Country);
                if (countryCode == "ALL") countryCode = "SA";

                var insertProjSql = @"
                    INSERT INTO Projects (CompanyId, Name, Type, Stage, EstimatedValue, Country, SiteRegion, SiteAddress, Description, TenderNumber, CreatedAt, UpdatedAt)
                    OUTPUT INSERTED.Id
                    VALUES (@CompanyId, @Name, 0, 1, @EstVal, @Country, @Region, @Address, @Desc, @Tender, GETUTCDATE(), GETUTCDATE());";

                projId = await crmConn.ExecuteScalarAsync<int>(insertProjSql, new
                {
                    CompanyId = defaultCompId,
                    Name = ((string)p.ProjectName ?? "").Trim(),
                    EstVal = (decimal?)(p.NetValue ?? p.ProjectValue ?? p.EstimatedBudgetValue),
                    Country = countryCode,
                    Region = ((string)p.CityTown ?? "").Trim(),
                    Address = ((string)p.LocationData ?? "").Trim(),
                    Desc = $"[Market Intelligence Lead - Client {customerCode}] {p.Sector ?? p.Industry ?? ""}".Trim(),
                    Tender = tenderRef
                });
            }
            else
            {
                projId = existingProjId.Value;
            }

            var existingLead = await crmConn.ExecuteScalarAsync<int?>(
                "SELECT Id FROM Leads WHERE ProjectId = @ProjId",
                new { ProjId = projId }
            );

            if (!existingLead.HasValue)
            {
                var insertLeadSql = @"
                    INSERT INTO Leads (ProjectId, Stage, Source, Priority, Probability, Notes, CreatedAt, UpdatedAt)
                    VALUES (@ProjectId, 0, 1, 2, 70, @Notes, GETUTCDATE(), GETUTCDATE());";

                await crmConn.ExecuteAsync(insertLeadSql, new
                {
                    ProjectId = projId,
                    Notes = $"Generated from Market Intelligence whitespace detection. Existing Client: {customerCode}. {customNotes ?? ""}".Trim()
                });
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error converting MEED project {Id} to CRM Lead", meedProjectId);
            return false;
        }
    }

    public async Task<ClientProjectsDetailDto?> GetClientProjectsDetailAsync(string customerCode)
    {
        try
        {
            using var conn = new SqlConnection(_meedConnStr);
            await conn.OpenAsync();

            var cust = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT CustomerCode, CustomerName, Country FROM Market_Internal_Customers WHERE CustomerCode = @Code",
                new { Code = customerCode }
            );

            if (cust == null) return null;

            var unlistedSql = @"
                SELECT DISTINCT
                    m.CustomerCode,
                    m.CustomerName,
                    m.MeedCompanyName,
                    m.Country,
                    p.Id as InternalId,
                    p.MeedProjectId,
                    p.ProjectName,
                    p.CityTown,
                    p.LocationData,
                    p.NetValue,
                    p.Stage,
                    p.Status,
                    p.LastUpdatedOn,
                    p.MeedUrl,
                    s.RoleCategory,
                    s.ContactPerson,
                    s.Phone,
                    s.Email,
                    0 as IsListed,
                    ISNULL(p.NetValue, 0) as SortVal
                FROM Market_Company_Matches m
                INNER JOIN Meed_Stakeholders s ON s.CompanyName = m.MeedCompanyName
                INNER JOIN Meed_Projects p ON p.Id = s.ProjectId
                WHERE m.CustomerCode = @Code
                  AND NOT EXISTS (
                      SELECT 1 FROM Market_Internal_Projects ip 
                      WHERE ip.CustomerCode = m.CustomerCode 
                        AND (
                            ip.ProjectName = p.ProjectName
                            OR p.ProjectName LIKE '%' + ip.CleanProjectName + '%'
                            OR ip.ProjectName LIKE '%' + p.ProjectName + '%'
                        )
                  )
                ORDER BY SortVal DESC, p.MeedProjectId DESC;";

            var listedMeedSql = @"
                SELECT DISTINCT
                    m.CustomerCode,
                    m.CustomerName,
                    m.MeedCompanyName,
                    m.Country,
                    p.Id as InternalId,
                    p.MeedProjectId,
                    p.ProjectName,
                    p.CityTown,
                    p.LocationData,
                    p.NetValue,
                    p.Stage,
                    p.Status,
                    p.LastUpdatedOn,
                    p.MeedUrl,
                    s.RoleCategory,
                    s.ContactPerson,
                    s.Phone,
                    s.Email,
                    1 as IsListed,
                    ISNULL(p.NetValue, 0) as SortVal
                FROM Market_Company_Matches m
                INNER JOIN Meed_Stakeholders s ON s.CompanyName = m.MeedCompanyName
                INNER JOIN Meed_Projects p ON p.Id = s.ProjectId
                WHERE m.CustomerCode = @Code
                  AND EXISTS (
                      SELECT 1 FROM Market_Internal_Projects ip 
                      WHERE ip.CustomerCode = m.CustomerCode 
                        AND (
                            ip.ProjectName = p.ProjectName
                            OR p.ProjectName LIKE '%' + ip.CleanProjectName + '%'
                            OR ip.ProjectName LIKE '%' + p.ProjectName + '%'
                        )
                  )
                ORDER BY SortVal DESC, p.MeedProjectId DESC;";

            var internalSql = @"
                SELECT 
                    ProjectCode, CustomerCode, ProjectName, Country, ProjectLocation,
                    MainSupplyLocation, TotalProjectQty, StartDate, Duration, ClientName,
                    ConsultantName, SalesPerson, EnquiryType, PayTerm, PossibilityToSuccess, BDMName
                FROM Market_Internal_Projects
                WHERE CustomerCode = @Code
                ORDER BY ISNULL(TotalProjectQty, 0) DESC, StartDate DESC;";

            var unlisted = (await conn.QueryAsync<MarketIntelligenceProjectDto>(unlistedSql, new { Code = customerCode })).ToList();
            var listedMeed = (await conn.QueryAsync<MarketIntelligenceProjectDto>(listedMeedSql, new { Code = customerCode })).ToList();
            var internalProjects = (await conn.QueryAsync<MarketInternalProjectDto>(internalSql, new { Code = customerCode })).ToList();

            var unlistedVal = unlisted.Sum(p => p.NetValue ?? 0);
            var inHandVal = listedMeed.Sum(p => p.NetValue ?? 0);

            return new ClientProjectsDetailDto
            {
                CustomerCode = cust.CustomerCode,
                CustomerName = cust.CustomerName,
                Country = cust.Country,
                UnlistedValueM = unlistedVal,
                InHandValueM = inHandVal,
                TotalPipelineValueM = unlistedVal + inHandVal,
                UnlistedProjects = unlisted,
                ListedProjects = listedMeed,
                InternalProjects = internalProjects
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching client project breakdown for {Code}", customerCode);
            return null;
        }
    }
}
