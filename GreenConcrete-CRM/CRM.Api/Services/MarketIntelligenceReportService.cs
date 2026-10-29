using System.Data;
using CRM.Api.Reports;
using CRM.Shared.DTOs;
using Dapper;
using Microsoft.Data.SqlClient;
using QuestPDF.Fluent;

namespace CRM.Api.Services;

public class MarketIntelligenceReportService : IMarketIntelligenceReportService
{
    private readonly string _meedConnStr;
    private readonly string _crmConnStr;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<MarketIntelligenceReportService> _logger;

    public MarketIntelligenceReportService(
        IConfiguration config, 
        IWebHostEnvironment env,
        ILogger<MarketIntelligenceReportService> logger)
    {
        _env = env;
        _logger = logger;
        _meedConnStr = config.GetConnectionString("MeedRunnerDb")
            ?? config.GetConnectionString("MeedRunnerDb_Server")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=MeedRunner;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";

        _crmConnStr = config.GetConnectionString("CrmDb")
            ?? config.GetConnectionString("CrmDb_Server")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=CRMLeads;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";
    }

    public async Task<MarketIntelligenceReportDto> GetReportDataAsync(int? year = null)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var dto = new MarketIntelligenceReportDto
        {
            ReportYear = targetYear,
            GeneratedAt = DateTime.UtcNow
        };

        try
        {
            using var meedConn = new SqlConnection(_meedConnStr);
            await meedConn.OpenAsync();

            var yearPattern = $"%{targetYear}%";

            // 1. MEED Project status counts by country
            var meedStatusSql = @"
                SELECT 
                    CASE 
                        WHEN Country = 'UAE' THEN 'UAE'
                        WHEN Country = 'Saudi Arabia' THEN 'KSA'
                        WHEN Country = 'Egypt' THEN 'EGY'
                    END AS CountryCode,
                    COUNT(*) AS TotalProjects,
                    SUM(CASE WHEN Status LIKE 'Under Construction%' THEN 1 ELSE 0 END) AS UnderConstruction,
                    SUM(CASE WHEN Status = 'On Hold' THEN 1 ELSE 0 END) AS OnHold,
                    SUM(CASE WHEN Status = 'Contract Awarded' THEN 1 ELSE 0 END) AS Awarded,
                    SUM(CASE WHEN Status = 'Cancelled' THEN 1 ELSE 0 END) AS Cancelled
                FROM Meed_Projects
                WHERE Country IN ('UAE', 'Saudi Arabia', 'Egypt')
                  AND (LastUpdatedOn LIKE @YearPattern OR YEAR(TRY_CONVERT(date, LastUpdatedOn)) = @Year)
                GROUP BY Country";

            var meedStatusRows = (await meedConn.QueryAsync(meedStatusSql, new { YearPattern = yearPattern, Year = targetYear })).ToList();

            // Fallback if year filter returns 0 (e.g. future or empty year)
            if (!meedStatusRows.Any())
            {
                var fallbackSql = @"
                    SELECT 
                        CASE 
                            WHEN Country = 'UAE' THEN 'UAE'
                            WHEN Country = 'Saudi Arabia' THEN 'KSA'
                            WHEN Country = 'Egypt' THEN 'EGY'
                        END AS CountryCode,
                        COUNT(*) AS TotalProjects,
                        SUM(CASE WHEN Status LIKE 'Under Construction%' THEN 1 ELSE 0 END) AS UnderConstruction,
                        SUM(CASE WHEN Status = 'On Hold' THEN 1 ELSE 0 END) AS OnHold,
                        SUM(CASE WHEN Status = 'Contract Awarded' THEN 1 ELSE 0 END) AS Awarded,
                        SUM(CASE WHEN Status = 'Cancelled' THEN 1 ELSE 0 END) AS Cancelled
                    FROM Meed_Projects
                    WHERE Country IN ('UAE', 'Saudi Arabia', 'Egypt')
                    GROUP BY Country";
                meedStatusRows = (await meedConn.QueryAsync(fallbackSql)).ToList();
            }

            var meedDict = meedStatusRows
                .Where(r => r.CountryCode != null)
                .ToDictionary(r => (string)r.CountryCode, r => r);

            // 2. MEED Clients per country
            var meedClientsSql = @"
                SELECT 
                    CASE 
                        WHEN p.Country = 'UAE' THEN 'UAE'
                        WHEN p.Country = 'Saudi Arabia' THEN 'KSA'
                        WHEN p.Country = 'Egypt' THEN 'EGY'
                    END AS CountryCode,
                    COUNT(DISTINCT s.CompanyName) as MeedClients
                FROM Meed_Stakeholders s
                JOIN Meed_Projects p ON p.Id = s.ProjectId
                WHERE p.Country IN ('UAE', 'Saudi Arabia', 'Egypt')
                  AND (p.LastUpdatedOn LIKE @YearPattern OR YEAR(TRY_CONVERT(date, p.LastUpdatedOn)) = @Year)
                GROUP BY p.Country";

            var meedClientsRows = (await meedConn.QueryAsync(meedClientsSql, new { YearPattern = yearPattern, Year = targetYear })).ToList();
            var meedClientsDict = meedClientsRows
                .Where(r => r.CountryCode != null)
                .ToDictionary(r => (string)r.CountryCode, r => (int)r.MeedClients);

            // 3. Deduplicated MEED clients total
            var dedupClientsSql = @"
                SELECT COUNT(DISTINCT s.CompanyName) as DeduplicatedTotal
                FROM Meed_Stakeholders s
                JOIN Meed_Projects p ON p.Id = s.ProjectId
                WHERE p.Country IN ('UAE', 'Saudi Arabia', 'Egypt')
                  AND (p.LastUpdatedOn LIKE @YearPattern OR YEAR(TRY_CONVERT(date, p.LastUpdatedOn)) = @Year)";
            var dedupClients = await meedConn.ExecuteScalarAsync<int>(dedupClientsSql, new { YearPattern = yearPattern, Year = targetYear });
            if (dedupClients == 0)
            {
                dedupClients = meedClientsDict.Values.Sum();
            }

            // 4. ERP Metrics from Market_Internal_* in MeedRunnerDb
            var erpSql = @"
                SELECT 
                    c.Country,
                    COUNT(DISTINCT c.CustomerCode) as ErpClients,
                    COUNT(DISTINCT p.ProjectCode) as ErpProjects,
                    SUM(CASE WHEN p.EnquiryType LIKE '%HAND%' OR p.PossibilityToSuccess = 'High' THEN 1 ELSE 0 END) as InHand
                FROM Market_Internal_Customers c
                LEFT JOIN Market_Internal_Projects p ON p.CustomerCode = c.CustomerCode AND p.Country = c.Country
                GROUP BY c.Country";

            var erpRows = (await meedConn.QueryAsync(erpSql)).ToList();
            var erpDict = erpRows.ToDictionary(r => (string)r.Country, r => r);

            // Fetch CRMLeads metrics for UAE / Egypt if higher/more complete
            using var crmConn = new SqlConnection(_crmConnStr);
            await crmConn.OpenAsync();
            var crmSql = @"
                SELECT 
                    Country,
                    COUNT(DISTINCT CompanyId) as Clients,
                    COUNT(*) as Projects,
                    SUM(CASE WHEN Stage = 1 THEN 1 ELSE 0 END) as InHand
                FROM Projects
                WHERE Country IN ('AE', 'SA', 'EG')
                GROUP BY Country";
            var crmRows = (await crmConn.QueryAsync(crmSql)).ToList();
            var crmDict = crmRows.ToDictionary(r => (string)r.Country, r => r);

            // Build Country DTOs
            dto.UnitedArabEmirates = BuildCountryDto("UAE", "United Arab Emirates", "2026 country snapshot — MEED platform vs ERP system", ReportColors.UaeBlue, meedDict, meedClientsDict, erpDict, crmDict, "AE");
            dto.SaudiArabia = BuildCountryDto("KSA", "Saudi Arabia", "2026 country snapshot — MEED platform vs refreshed KSA ERP customer-project data", ReportColors.CorporateGreen, meedDict, meedClientsDict, erpDict, crmDict, "SA");
            dto.Egypt = BuildCountryDto("EGY", "Egypt", "2026 country snapshot — MEED platform vs ERP system", ReportColors.EgyptOrange, meedDict, meedClientsDict, erpDict, crmDict, "EG");

            // Build Country Comparison Rows (UAE, KSA, Egypt)
            dto.CountryComparisonRows = new List<CountryComparisonRowDto>
            {
                CreateComparisonRow(dto.UnitedArabEmirates),
                CreateComparisonRow(dto.SaudiArabia),
                CreateComparisonRow(dto.Egypt)
            };

            // Build Total Row & Executive Dashboard (Strict Dynamic Reconciliation)
            dto.TotalComparisonRow = new CountryComparisonRowDto
            {
                CountryName = "TOTAL — 3 countries",
                CountryCode = "ALL",
                MeedClients = dedupClients > 0 ? dedupClients : dto.CountryComparisonRows.Sum(r => r.MeedClients),
                ErpClients = dto.CountryComparisonRows.Sum(r => r.ErpClients),
                MeedProjects = dto.CountryComparisonRows.Sum(r => r.MeedProjects),
                ErpProjects = dto.CountryComparisonRows.Sum(r => r.ErpProjects),
                ErpInHand = dto.CountryComparisonRows.Sum(r => r.ErpInHand),
                UnderConstruction = dto.CountryComparisonRows.Sum(r => r.UnderConstruction),
                OnHold = dto.CountryComparisonRows.Sum(r => r.OnHold),
                Awarded = dto.CountryComparisonRows.Sum(r => r.Awarded),
                Cancelled = dto.CountryComparisonRows.Sum(r => r.Cancelled)
            };

            dto.Executive = new ExecutiveDashboardDto
            {
                MeedClients = dto.TotalComparisonRow.MeedClients,
                ErpClients = dto.TotalComparisonRow.ErpClients,
                MeedProjects = dto.TotalComparisonRow.MeedProjects,
                ErpProjects = dto.TotalComparisonRow.ErpProjects,
                ErpInHand = dto.TotalComparisonRow.ErpInHand,
                UnderConstruction = dto.TotalComparisonRow.UnderConstruction,
                OnHold = dto.TotalComparisonRow.OnHold,
                Awarded = dto.TotalComparisonRow.Awarded,
                Cancelled = dto.TotalComparisonRow.Cancelled
            };

            // 5. Query Client Matrix - Top 25 Combined
            var clientMatrixSql = @"
                WITH ClientMeedProjects AS (
                    SELECT DISTINCT
                        m.CustomerCode,
                        m.CustomerName,
                        m.Country,
                        p.Id as MeedProjectId,
                        p.Status as MeedProjectStatus,
                        CASE 
                            WHEN EXISTS (
                                SELECT 1 FROM Market_Internal_Projects ip 
                                WHERE ip.CustomerCode = m.CustomerCode 
                                  AND (
                                      ip.ProjectName = p.ProjectName
                                      OR p.ProjectName LIKE '%' + ip.CleanProjectName + '%'
                                      OR ip.ProjectName LIKE '%' + p.ProjectName + '%'
                                  )
                            ) THEN 1 
                            ELSE 0 
                        END as IsInHand
                    FROM Market_Company_Matches m
                    INNER JOIN Meed_Stakeholders s ON s.CompanyName = m.MeedCompanyName
                    INNER JOIN Meed_Projects p ON p.Id = s.ProjectId
                    WHERE p.Country IN ('Saudi Arabia', 'UAE', 'Egypt')
                      AND (p.LastUpdatedOn LIKE @YearPattern OR YEAR(TRY_CONVERT(date, p.LastUpdatedOn)) = @Year)
                ),
                ClientERPProjects AS (
                    SELECT 
                        CustomerCode,
                        Country,
                        COUNT(DISTINCT ProjectCode) as TotalERPProjects
                    FROM Market_Internal_Projects
                    GROUP BY CustomerCode, Country
                )
                SELECT
                    cmp.CustomerName,
                    cmp.Country,
                    COUNT(DISTINCT cmp.MeedProjectId) as TotalMeedProjects,
                    ISNULL(cep.TotalERPProjects, 0) as TotalERPProjects,
                    SUM(CASE WHEN cmp.IsInHand = 1 THEN 1 ELSE 0 END) as InHand_Listed,
                    SUM(CASE WHEN cmp.IsInHand = 0 THEN 1 ELSE 0 END) as Unlisted_Opp,
                    SUM(CASE WHEN cmp.MeedProjectStatus LIKE 'Under Construction%' THEN 1 ELSE 0 END) as UnderConstruction,
                    SUM(CASE WHEN cmp.MeedProjectStatus = 'On Hold' THEN 1 ELSE 0 END) as OnHold,
                    SUM(CASE WHEN cmp.MeedProjectStatus = 'Contract Awarded' THEN 1 ELSE 0 END) as ContractAwarded,
                    SUM(CASE WHEN cmp.MeedProjectStatus = 'Cancelled' THEN 1 ELSE 0 END) as Cancelled
                FROM ClientMeedProjects cmp
                LEFT JOIN ClientERPProjects cep ON cmp.CustomerCode = cep.CustomerCode AND cmp.Country = cep.Country
                GROUP BY cmp.CustomerName, cmp.Country, cep.TotalERPProjects
                ORDER BY COUNT(DISTINCT cmp.MeedProjectId) DESC";

            var clientRows = (await meedConn.QueryAsync(clientMatrixSql, new { YearPattern = yearPattern, Year = targetYear })).ToList();

            var allMappedItems = new List<ClientRankingItemDto>();
            int rk = 1;
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in clientRows)
            {
                string name = (string)r.CustomerName;
                string country = (string)r.Country;
                string key = $"{name}|{country}";

                if (seenKeys.Contains(key)) continue;
                seenKeys.Add(key);

                allMappedItems.Add(new ClientRankingItemDto
                {
                    Rank = rk++,
                    ClientName = name,
                    CountryCode = country,
                    MeedProjects = (int)r.TotalMeedProjects,
                    ErpProjects = (int)r.TotalERPProjects,
                    InHandListed = (int)r.InHand_Listed,
                    UnlistedOpportunity = (int)r.Unlisted_Opp,
                    UnderConstruction = (int)r.UnderConstruction,
                    OnHold = (int)r.OnHold,
                    Awarded = (int)r.ContractAwarded,
                    Cancelled = (int)r.Cancelled
                });
            }

            dto.Top25Combined = allMappedItems.Take(25).ToList();

            // UAE Top 8
            dto.UnitedArabEmirates.TopClients = allMappedItems
                .Where(c => c.CountryCode.Equals("UAE", StringComparison.OrdinalIgnoreCase))
                .Take(8)
                .ToList();

            // Egypt Top 5
            dto.Egypt.TopClients = allMappedItems
                .Where(c => c.CountryCode.Equals("EGY", StringComparison.OrdinalIgnoreCase))
                .Take(5)
                .ToList();

            // KSA Comparison - Left: MEED clients; Right: Top ERP Customers from Market_Internal_Projects
            var ksaErpTopSql = @"
                SELECT TOP 10
                    c.CustomerName,
                    COUNT(p.Id) as ProjectCount
                FROM Market_Internal_Projects p
                JOIN Market_Internal_Customers c ON p.CustomerCode = c.CustomerCode AND p.Country = c.Country
                WHERE p.Country = 'KSA'
                GROUP BY c.CustomerName
                ORDER BY COUNT(p.Id) DESC";
            var ksaErpTop = (await meedConn.QueryAsync(ksaErpTopSql)).ToList();

            var ksaMeedTop = allMappedItems
                .Where(c => c.CountryCode.Equals("KSA", StringComparison.OrdinalIgnoreCase))
                .Take(8)
                .ToList();

            var ksaComparisons = new List<KsaClientComparisonItemDto>();
            int meedCount = ksaMeedTop.Count;
            int erpCount = ksaErpTop.Count;
            int maxKsaRows = Math.Max(meedCount, Math.Min(8, erpCount));

            for (int i = 0; i < maxKsaRows; i++)
            {
                var meedItem = i < meedCount ? ksaMeedTop[i] : null;
                var erpItem = i < erpCount ? ksaErpTop[i] : null;

                ksaComparisons.Add(new KsaClientComparisonItemDto
                {
                    MeedRank = meedItem?.Rank ?? (i + 1),
                    MeedClient = meedItem?.ClientName ?? "-",
                    MeedProjects = meedItem?.MeedProjects ?? 0,
                    ErpCustomer = erpItem != null ? (string)erpItem.CustomerName : "-",
                    ErpProjects = erpItem != null ? (int)erpItem.ProjectCount : 0
                });
            }

            dto.SaudiArabia.KsaComparisons = ksaComparisons;
            dto.SaudiArabia.SourceNote = "Source note: MEED names/counts remain dynamic from MEED platform. ERP names/counts are from active customer-project rows in ERP.";
            dto.UnitedArabEmirates.SourceNote = "Full client detail: See the complete 25-client combined ranking in Section 3.";
            dto.Egypt.SourceNote = "Full client detail: See the complete 25-client combined ranking in Section 3.";

            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error assembling Market Intelligence report data for year {Year}", targetYear);
            return dto;
        }
    }

    public async Task<byte[]> GeneratePdfAsync(int? year = null)
    {
        var data = await GetReportDataAsync(year);
        var logoPath = ResolveLogoPath();

        var document = new MarketIntelligencePdfDocument(data, logoPath);
        return document.GeneratePdf();
    }

    private string? ResolveLogoPath()
    {
        // 1. Check in CRM.Api Assets
        var pathInApi = Path.Combine(_env.ContentRootPath, "Assets", "gcc_report_logo.jpeg");
        if (File.Exists(pathInApi)) return pathInApi;

        // 2. Check in AppContext BaseDirectory
        var pathInBase = Path.Combine(AppContext.BaseDirectory, "Assets", "gcc_report_logo.jpeg");
        if (File.Exists(pathInBase)) return pathInBase;

        // 3. Check in CRM.Web wwwroot
        var webRoot = Path.Combine(_env.ContentRootPath, "..", "CRM.Web", "wwwroot", "images", "gcc_report_logo.jpeg");
        if (File.Exists(webRoot)) return Path.GetFullPath(webRoot);

        // 4. Check direct disk path
        const string fallbackDisk = @"D:\ERP\Multi Soruce Lead\CRM.Web\wwwroot\images\gcc_report_logo.jpeg";
        if (File.Exists(fallbackDisk)) return fallbackDisk;

        return null;
    }

    private static CountryDetailDto BuildCountryDto(
        string code,
        string name,
        string subtitle,
        string accentColor,
        Dictionary<string, dynamic> meedDict,
        Dictionary<string, int> meedClientsDict,
        Dictionary<string, dynamic> erpDict,
        Dictionary<string, dynamic> crmDict,
        string crmCode)
    {
        var dto = new CountryDetailDto
        {
            CountryCode = code,
            CountryName = name,
            Subtitle = subtitle,
            AccentColorHex = accentColor
        };

        if (meedDict.TryGetValue(code, out var meedRow))
        {
            dto.MeedProjects = (int)meedRow.TotalProjects;
            dto.UnderConstruction = (int)meedRow.UnderConstruction;
            dto.OnHold = (int)meedRow.OnHold;
            dto.Awarded = (int)meedRow.Awarded;
            dto.Cancelled = (int)meedRow.Cancelled;
        }

        if (meedClientsDict.TryGetValue(code, out var meedClients))
        {
            dto.MeedClients = meedClients;
        }

        // ERP values: Prefer CRMLeads for UAE/EGY if larger, or Market_Internal for KSA
        if (code == "KSA" && erpDict.TryGetValue("KSA", out var ksaErp))
        {
            dto.ErpClients = (int)ksaErp.ErpClients;
            dto.ErpProjects = (int)ksaErp.ErpProjects;
            dto.ErpInHand = (int)ksaErp.InHand;
        }
        else if (crmDict.TryGetValue(crmCode, out var crmRow))
        {
            dto.ErpClients = (int)crmRow.Clients;
            dto.ErpProjects = (int)crmRow.Projects;
            dto.ErpInHand = (int)crmRow.InHand;
        }
        else if (erpDict.TryGetValue(code, out var fallbackErp))
        {
            dto.ErpClients = (int)fallbackErp.ErpClients;
            dto.ErpProjects = (int)fallbackErp.ErpProjects;
            dto.ErpInHand = (int)fallbackErp.InHand;
        }

        return dto;
    }

    private static CountryComparisonRowDto CreateComparisonRow(CountryDetailDto country)
    {
        return new CountryComparisonRowDto
        {
            CountryCode = country.CountryCode,
            CountryName = $"{country.CountryName}\n({country.CountryCode})",
            MeedClients = country.MeedClients,
            ErpClients = country.ErpClients,
            MeedProjects = country.MeedProjects,
            ErpProjects = country.ErpProjects,
            ErpInHand = country.ErpInHand,
            UnderConstruction = country.UnderConstruction,
            OnHold = country.OnHold,
            Awarded = country.Awarded,
            Cancelled = country.Cancelled
        };
    }
}
