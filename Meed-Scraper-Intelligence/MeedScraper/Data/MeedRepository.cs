using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using Dapper;
using MeedScraper.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace MeedScraper.Data;

public class MeedRepository
{
    private readonly string _connectionString;
    private readonly string? _localConnectionString;
    private readonly ILogger<MeedRepository>? _logger;

    public MeedRepository(IConfiguration configuration, ILogger<MeedRepository>? logger = null)
    {
        _connectionString = configuration.GetConnectionString("MeedRunnerDb")
            ?? configuration.GetConnectionString("MeedRunnerDb_Server")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=MeedRunner;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";

        _localConnectionString = configuration.GetConnectionString("MeedRunnerDb_Local")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;TrustServerCertificate=True;";

        _logger = logger;
        SqlMapper.Settings.CommandTimeout = 120;
    }

    private SqlConnection GetConnection() => new SqlConnection(_connectionString);

    private SqlConnection? GetLocalConnection()
    {
        if (string.IsNullOrWhiteSpace(_localConnectionString) ||
            _localConnectionString.Equals(_connectionString, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return new SqlConnection(_localConnectionString);
    }

    private async Task ExecuteDualAsync(Func<SqlConnection, Task> action, string operationName)
    {
        // 1. Primary (Live Server) with auto-retry for transient network/VPN glitches
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var liveConn = GetConnection();
                await action(liveConn);
                break;
            }
            catch (Exception ex) when (attempt < 3)
            {
                _logger?.LogWarning("⚠️ [LIVE DB RETRY {Attempt}/3] Transient connection glitch on {Op}: {Msg}. Retrying in 2s...", attempt, operationName, ex.Message);
                await Task.Delay(2000);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "❌ [LIVE DB ERROR] Failed {Op} on primary database after 3 attempts: {Msg}", operationName, ex.Message);
                throw;
            }
        }

        // 2. Secondary (Local Database Mirror)
        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    await action(localConn);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning("⚠️ [LOCAL DB MIRROR] Failed {Op} on local database: {Msg}", operationName, ex.Message);
                }
            }
        }
    }

    public async Task<MeedProjectRecord?> GetByMeedIdAsync(long meedProjectId)
    {
        try
        {
            using var conn = GetConnection();
            var record = await conn.QueryFirstOrDefaultAsync<MeedProjectRecord>(
                "SELECT * FROM Meed_Projects WHERE MeedProjectId = @MeedProjectId", 
                new { MeedProjectId = meedProjectId });
            if (record != null) return record;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("⚠️ Primary DB read failed for project {Id}, trying local mirror: {Msg}", meedProjectId, ex.Message);
        }

        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    return await localConn.QueryFirstOrDefaultAsync<MeedProjectRecord>(
                        "SELECT * FROM Meed_Projects WHERE MeedProjectId = @MeedProjectId", 
                        new { MeedProjectId = meedProjectId });
                }
                catch { }
            }
        }
        return null;
    }

    public async Task<MeedProjectRecord?> FindExistingProjectByNameOrIdAsync(long meedProjectId, string? projectName, string? country)
    {
        var cleanName = projectName?.Trim();
        var cleanCountry = country?.Trim();

        try
        {
            using var conn = GetConnection();
            var record = await conn.QueryFirstOrDefaultAsync<MeedProjectRecord>(
                @"SELECT TOP 1 
                    p.Id, p.MeedProjectId, p.ProjectName, p.Country, p.LastUpdatedOn, p.ScrapeStatus,
                    ISNULL((SELECT COUNT(*) FROM Meed_Stakeholders s WHERE s.ProjectId = p.Id AND s.Phone IS NOT NULL AND LTRIM(RTRIM(s.Phone)) <> ''), 0) AS PhoneCount,
                    ISNULL((SELECT COUNT(*) FROM Meed_Stakeholders s WHERE s.ProjectId = p.Id AND s.Email IS NOT NULL AND LTRIM(RTRIM(s.Email)) <> ''), 0) AS EmailCount
                  FROM Meed_Projects p
                  WHERE p.MeedProjectId = @MeedProjectId 
                     OR (p.ProjectName = @ProjectName AND (@Country IS NULL OR p.Country = @Country))",
                new { MeedProjectId = meedProjectId, ProjectName = cleanName, Country = cleanCountry });

            if (record != null) return record;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("⚠️ Primary DB lookup failed for {Name} / #{Id}, trying local mirror: {Msg}", projectName, meedProjectId, ex.Message);
        }

        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    return await localConn.QueryFirstOrDefaultAsync<MeedProjectRecord>(
                        @"SELECT TOP 1 
                            p.Id, p.MeedProjectId, p.ProjectName, p.Country, p.LastUpdatedOn, p.ScrapeStatus,
                            ISNULL((SELECT COUNT(*) FROM Meed_Stakeholders s WHERE s.ProjectId = p.Id AND s.Phone IS NOT NULL AND LTRIM(RTRIM(s.Phone)) <> ''), 0) AS PhoneCount,
                            ISNULL((SELECT COUNT(*) FROM Meed_Stakeholders s WHERE s.ProjectId = p.Id AND s.Email IS NOT NULL AND LTRIM(RTRIM(s.Email)) <> ''), 0) AS EmailCount
                          FROM Meed_Projects p
                          WHERE p.MeedProjectId = @MeedProjectId 
                             OR (p.ProjectName = @ProjectName AND (@Country IS NULL OR p.Country = @Country))",
                        new { MeedProjectId = meedProjectId, ProjectName = cleanName, Country = cleanCountry });
                }
                catch { }
            }
        }
        return null;
    }

    public async Task<List<MeedProjectRecord>> GetProjectsMissingContactsAsync(int limit = 50)
    {
        var sql = @"
            SELECT TOP (@Limit)
                p.Id, p.MeedProjectId, p.ProjectName, p.MeedUrl, p.Country, p.CityTown,
                p.Industry, p.Sector, p.Stage, p.Status, p.NetValue, p.LastUpdatedOn,
                0 AS PhoneCount, 0 AS EmailCount
            FROM Meed_Projects p
            WHERE p.ScrapeStatus = 'Done'
              AND p.MeedProjectId > 0
              AND NOT EXISTS (
                  SELECT 1 
                  FROM Meed_Stakeholders s 
                  WHERE s.ProjectId = p.Id 
                    AND (
                         (s.Phone IS NOT NULL AND LEN(LTRIM(RTRIM(s.Phone))) > 0)
                      OR (s.Email IS NOT NULL AND LEN(LTRIM(RTRIM(s.Email))) > 0)
                    )
              )
            ORDER BY 
                CASE WHEN TRY_CONVERT(date, p.LastUpdatedOn, 103) IS NOT NULL 
                     THEN TRY_CONVERT(date, p.LastUpdatedOn, 103) 
                     ELSE '2000-01-01' END DESC,
                p.Id DESC;";

        try
        {
            using var conn = GetConnection();
            var rows = await conn.QueryAsync<MeedProjectRecord>(sql, new { Limit = limit });
            return rows.AsList();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("⚠️ Primary DB failed for GetProjectsMissingContactsAsync: {Msg}", ex.Message);
            var localConn = GetLocalConnection();
            if (localConn != null)
            {
                using (localConn)
                {
                    var rows = await localConn.QueryAsync<MeedProjectRecord>(sql, new { Limit = limit });
                    return rows.AsList();
                }
            }
            return new List<MeedProjectRecord>();
        }
    }

    // Known scraper bot-detection / garbage page titles that must never be saved as real projects
    private static readonly HashSet<string> _invalidProjectNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Robot Detection", "Access Denied", "Captcha", "Are You a Robot",
        "Please Verify", "Security Check", "Forbidden", "Error", "Page Not Found", "404"
    };

    private static bool IsInvalidProjectName(string? name) =>
        string.IsNullOrWhiteSpace(name) || _invalidProjectNames.Contains(name.Trim());

    private async Task<int> UpsertInitialProjectInternalAsync(SqlConnection conn, ProjectSearchListItem item, int pageNumber, string? partitionKey)
    {
        await conn.OpenAsync();

        var existing = await conn.QueryFirstOrDefaultAsync<MeedProjectRecord>(
            "SELECT Id, ScrapeStatus, PageNumberDiscovered FROM Meed_Projects WHERE MeedProjectId = @MeedProjectId",
            new { item.MeedProjectId });

        if (existing != null)
        {
            if (!existing.PageNumberDiscovered.HasValue || existing.PageNumberDiscovered == 0)
            {
                await conn.ExecuteAsync(@"
                    UPDATE Meed_Projects 
                    SET PageNumberDiscovered = @PageNumber, 
                        PartitionDiscovered = ISNULL(PartitionDiscovered, @PartitionKey)
                    WHERE Id = @Id",
                    new { Id = existing.Id, PageNumber = pageNumber, PartitionKey = partitionKey });
            }
            return existing.Id;
        }

        var sql = @"
            INSERT INTO Meed_Projects (
                MeedProjectId, ProjectName, MeedUrl, Country, Industry, Status, NetValue, 
                LastUpdatedOn, PageNumberDiscovered, PartitionDiscovered, ScrapeStatus, FirstDiscoveredAt
            )
            OUTPUT INSERTED.Id
            VALUES (
                @MeedProjectId, @ProjectName, @ProjectUrl, @Country, @Industry, @Status, @NetValue,
                @LastUpdatedOn, @PageNumber, @PartitionKey, 'Started', GETUTCDATE()
            );";

        return await conn.ExecuteScalarAsync<int>(sql, new
        {
            item.MeedProjectId,
            item.ProjectName,
            item.ProjectUrl,
            item.Country,
            item.Industry,
            item.Status,
            item.NetValue,
            item.LastUpdatedOn,
            PageNumber = pageNumber,
            PartitionKey = partitionKey
        });
    }

    public async Task<int> UpsertInitialProjectAsync(ProjectSearchListItem item, int pageNumber, string? partitionKey = null)
    {
        // Guard: skip bot-detection / error pages that were scraped as fake project names
        if (IsInvalidProjectName(item.ProjectName))
            return -1;

        int primaryId = -1;
        using (var liveConn = GetConnection())
        {
            primaryId = await UpsertInitialProjectInternalAsync(liveConn, item, pageNumber, partitionKey);
        }

        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    await UpsertInitialProjectInternalAsync(localConn, item, pageNumber, partitionKey);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning("⚠️ [DUAL-WRITE] Failed to mirror initial project {Id} to local DB: {Msg}", item.MeedProjectId, ex.Message);
                }
            }
        }

        return primaryId;
    }

    public async Task UpdateStatusAsync(long meedProjectId, string status, string? errorMessage = null, int retryCount = 0)
    {
        await ExecuteDualAsync(async conn =>
        {
            await conn.ExecuteAsync(@"
                UPDATE Meed_Projects 
                SET ScrapeStatus = @Status, 
                    ErrorMessage = @ErrorMessage,
                    RetryCount = CASE WHEN @RetryCount > 0 THEN @RetryCount ELSE RetryCount END,
                    LastScrapedAt = CASE WHEN @Status = 'Done' THEN GETUTCDATE() ELSE LastScrapedAt END
                WHERE MeedProjectId = @MeedProjectId",
                new { MeedProjectId = meedProjectId, Status = status, ErrorMessage = errorMessage, RetryCount = retryCount });
        }, $"UpdateStatus({meedProjectId}, {status})");
    }

    private async Task SaveFullProjectInternalAsync(SqlConnection conn, MeedProjectRecord project)
    {
        await conn.OpenAsync();
        using var tx = conn.BeginTransaction();

        try
        {
            var updateProjectSql = @"
                UPDATE Meed_Projects 
                SET ProjectName = @ProjectName,
                    MeedUrl = @MeedUrl,
                    Country = @Country,
                    CityTown = @CityTown,
                    LocationData = @LocationData,
                    Industry = @Industry,
                    Sector = @Sector,
                    SubSector = @SubSector,
                    ProfileType = @ProfileType,
                    ContractType = @ContractType,
                    FacilityType = @FacilityType,
                    TerrainType = @TerrainType,
                    Stage = @Stage,
                    Status = @Status,
                    ProgressPercent = @ProgressPercent,
                    EstimatedBudgetValue = @EstimatedBudgetValue,
                    ProjectValue = @ProjectValue,
                    NetValue = @NetValue,
                    CashSpent = @CashSpent,
                    Description = @Description,
                    ScopeOfWork = @ScopeOfWork,
                    LastUpdatedOn = ISNULL(@LastUpdatedOn, LastUpdatedOn),
                    ScrapeStatus = 'Done',
                    ErrorMessage = NULL,
                    LastScrapedAt = GETUTCDATE()
                WHERE MeedProjectId = @MeedProjectId;";

            var affected = await conn.ExecuteAsync(updateProjectSql, project, tx);

            // Re-fetch project internal Id
            var internalId = await conn.ExecuteScalarAsync<int>(
                "SELECT Id FROM Meed_Projects WHERE MeedProjectId = @MeedProjectId", 
                new { project.MeedProjectId }, tx);

            if (internalId <= 0)
            {
                var insertSql = @"
                    INSERT INTO Meed_Projects (
                        MeedProjectId, ProjectName, MeedUrl, Country, CityTown, LocationData,
                        Industry, Sector, SubSector, ProfileType, ContractType, FacilityType,
                        TerrainType, Stage, Status, ProgressPercent, EstimatedBudgetValue,
                        ProjectValue, NetValue, CashSpent, Description, ScopeOfWork,
                        LastUpdatedOn, ScrapeStatus, FirstDiscoveredAt, LastScrapedAt
                    )
                    OUTPUT INSERTED.Id
                    VALUES (
                        @MeedProjectId, @ProjectName, @MeedUrl, @Country, @CityTown, @LocationData,
                        @Industry, @Sector, @SubSector, @ProfileType, @ContractType, @FacilityType,
                        @TerrainType, @Stage, @Status, @ProgressPercent, @EstimatedBudgetValue,
                        @ProjectValue, @NetValue, @CashSpent, @Description, @ScopeOfWork,
                        @LastUpdatedOn, 'Done', GETUTCDATE(), GETUTCDATE()
                    );";
                internalId = await conn.ExecuteScalarAsync<int>(insertSql, project, tx);
            }

            // Clear old child rows for this project to allow clean updates
            await conn.ExecuteAsync("DELETE FROM Meed_ProjectMilestones WHERE ProjectId = @Id", new { Id = internalId }, tx);
            await conn.ExecuteAsync("DELETE FROM Meed_Stakeholders WHERE ProjectId = @Id", new { Id = internalId }, tx);
            await conn.ExecuteAsync("DELETE FROM Meed_PotentialBidders WHERE ProjectId = @Id", new { Id = internalId }, tx);
            await conn.ExecuteAsync("DELETE FROM Meed_Capacities WHERE ProjectId = @Id", new { Id = internalId }, tx);
            await conn.ExecuteAsync("DELETE FROM Meed_RelatedPackages WHERE ProjectId = @Id", new { Id = internalId }, tx);

            // Insert Milestones
            foreach (var m in project.Milestones)
            {
                m.ProjectId = internalId;
                await conn.ExecuteAsync(@"
                    INSERT INTO Meed_ProjectMilestones (ProjectId, MilestoneName, MilestoneDate, Stage)
                    VALUES (@ProjectId, @MilestoneName, @MilestoneDate, @Stage)", m, tx);
            }

            // Insert Stakeholders
            foreach (var s in project.Stakeholders)
            {
                s.ProjectId = internalId;

                // Phone sanitization & validation
                if (!string.IsNullOrWhiteSpace(s.Phone))
                {
                    var cleanPhone = s.Phone.Trim();
                    var digits = System.Text.RegularExpressions.Regex.Replace(cleanPhone, @"[^\d]", "");
                    if (digits.Length < 7 || digits.Length > 16 || cleanPhone.Contains('\n') || cleanPhone.Contains('\r') || cleanPhone.StartsWith("-") || digits == "2026" || digits == "2027" || digits == "120" || digits == "38")
                    {
                        s.Phone = null;
                    }
                    else
                    {
                        s.Phone = cleanPhone;
                    }
                }

                // Email sanitization & validation
                if (!string.IsNullOrWhiteSpace(s.Email))
                {
                    var cleanEmail = s.Email.Trim().ToLowerInvariant();
                    if (cleanEmail.Contains('\n') || cleanEmail.Contains(' ') || cleanEmail.EndsWith("@greenconcrete.sa") || cleanEmail.EndsWith("@meed.com") || cleanEmail.EndsWith("@example.com"))
                    {
                        s.Email = null;
                    }
                    else
                    {
                        s.Email = s.Email.Trim();
                    }
                }

                await conn.ExecuteAsync(@"
                    INSERT INTO Meed_Stakeholders (ProjectId, RoleCategory, CompanyName, ContactPerson, Designation, Phone, Email, Website, Location)
                    VALUES (@ProjectId, @RoleCategory, @CompanyName, @ContactPerson, @Designation, @Phone, @Email, @Website, @Location)", s, tx);
            }

            // Insert Potential Bidders
            foreach (var b in project.PotentialBidders)
            {
                b.ProjectId = internalId;
                await conn.ExecuteAsync(@"
                    INSERT INTO Meed_PotentialBidders (ProjectId, BidderType, CompanyName, Phone, Country, BidStatus)
                    VALUES (@ProjectId, @BidderType, @CompanyName, @Phone, @Country, @BidStatus)", b, tx);
            }

            // Insert Capacities
            foreach (var c in project.Capacities)
            {
                c.ProjectId = internalId;
                await conn.ExecuteAsync(@"
                    INSERT INTO Meed_Capacities (ProjectId, MetricType, CapacityValue, Details)
                    VALUES (@ProjectId, @MetricType, @CapacityValue, @Details)", c, tx);
            }

            // Insert Packages
            foreach (var p in project.RelatedPackages)
            {
                p.ProjectId = internalId;
                await conn.ExecuteAsync(@"
                    INSERT INTO Meed_RelatedPackages (ProjectId, PackageName, Stage, PackageValue, MainContractor)
                    VALUES (@ProjectId, @PackageName, @Stage, @PackageValue, @MainContractor)", p, tx);
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task SaveFullProjectAsync(MeedProjectRecord project)
    {
        // Guard: never persist a bot-detection page as a real project
        if (IsInvalidProjectName(project.ProjectName))
            return;

        using (var liveConn = GetConnection())
        {
            await SaveFullProjectInternalAsync(liveConn, project);
        }

        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    await SaveFullProjectInternalAsync(localConn, project);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning("⚠️ [DUAL-WRITE] Failed to mirror full project {Id} to local DB: {Msg}", project.MeedProjectId, ex.Message);
                }
            }
        }
    }

    public async Task<IEnumerable<dynamic>> GetRecentScrapedProjectsAsync(int count = 10)
    {
        using var conn = GetConnection();
        return await conn.QueryAsync(@"
            SELECT TOP (@Count) 
                Id, MeedProjectId, ProjectName, Country, Industry, Stage, Status, 
                ProgressPercent, EstimatedBudgetValue, NetValue, ScrapeStatus, LastScrapedAt
            FROM Meed_Projects
            ORDER BY Id DESC", new { Count = count });
    }

    public async Task<IEnumerable<dynamic>> GetStakeholdersByProjectIdAsync(int internalProjectId)
    {
        using var conn = GetConnection();
        return await conn.QueryAsync(
            "SELECT * FROM Meed_Stakeholders WHERE ProjectId = @ProjectId",
            new { ProjectId = internalProjectId });
    }

    public async Task<IEnumerable<dynamic>> GetMilestonesByProjectIdAsync(int internalProjectId)
    {
        using var conn = GetConnection();
        return await conn.QueryAsync(
            "SELECT * FROM Meed_ProjectMilestones WHERE ProjectId = @ProjectId",
            new { ProjectId = internalProjectId });
    }

    public async Task<int> GetLastProcessedPageAsync(string jobName = "FullBatch")
    {
        using var conn = GetConnection();
        await conn.OpenAsync();

        // 1. Check if there are any pages with unfinished / failed / in-process projects to retry first
        var earliestIncompletePage = await conn.QueryFirstOrDefaultAsync<int?>(@"
            SELECT MIN(PageNumberDiscovered) 
            FROM Meed_Projects 
            WHERE ScrapeStatus <> 'Done' AND PageNumberDiscovered IS NOT NULL AND PageNumberDiscovered > 0");

        if (earliestIncompletePage.HasValue && earliestIncompletePage.Value > 0)
        {
            return earliestIncompletePage.Value;
        }

        // 2. Check the highest page number discovered with completed projects
        var maxCompletedPage = await conn.QueryFirstOrDefaultAsync<int?>(@"
            SELECT MAX(PageNumberDiscovered) 
            FROM Meed_Projects 
            WHERE ScrapeStatus = 'Done'");

        // 3. Check the state table
        var statePage = await conn.QueryFirstOrDefaultAsync<int?>(
            "SELECT CurrentPageNumber FROM Meed_ScraperState WHERE JobName = @JobName",
            new { JobName = jobName });

        var resumePage = Math.Max(maxCompletedPage ?? 1, statePage ?? 1);
        return Math.Max(resumePage, 1);
    }

    public async Task<List<MeedProjectRecord>> GetPendingOrFailedProjectsAsync()
    {
        using var conn = GetConnection();
        var sql = @"
            SELECT * FROM Meed_Projects 
            WHERE ScrapeStatus <> 'Done' 
            ORDER BY Id ASC";
        return (await conn.QueryAsync<MeedProjectRecord>(sql)).AsList();
    }

    public async Task<(int Total, int Done, int Failed, int InProcess)> GetDatabaseStatsAsync()
    {
        using var conn = GetConnection();
        var sql = @"
            SELECT 
                COUNT(*) AS Total,
                SUM(CASE WHEN ScrapeStatus = 'Done' THEN 1 ELSE 0 END) AS Done,
                SUM(CASE WHEN ScrapeStatus = 'Failed' OR ScrapeStatus LIKE 'Discontinue%' THEN 1 ELSE 0 END) AS Failed,
                SUM(CASE WHEN ScrapeStatus = 'In Process' OR ScrapeStatus = 'Pending' THEN 1 ELSE 0 END) AS InProcess
            FROM Meed_Projects";
        return await conn.QueryFirstOrDefaultAsync<(int Total, int Done, int Failed, int InProcess)>(sql);
    }

    public async Task<(int ResumePage, bool IsCompleted)> GetPartitionProgressAsync(string partitionKey)
    {
        using var conn = GetConnection();
        var state = await conn.QueryFirstOrDefaultAsync<(int CurrentPageNumber, bool IsCompleted)>(@"
            SELECT CurrentPageNumber, ISNULL(IsCompleted, 0) AS IsCompleted 
            FROM Meed_ScraperState 
            WHERE JobName = @JobName", 
            new { JobName = $"Partition_{partitionKey}" });
        
        if (state == default)
        {
            return (1, false);
        }
        return (Math.Max(state.CurrentPageNumber, 1), state.IsCompleted);
    }

    public async Task SavePartitionProgressAsync(string partitionKey, int pageNumber, bool isCompleted = false)
    {
        await ExecuteDualAsync(async conn =>
        {
            var sql = @"
                DECLARE @totalDone INT = (SELECT COUNT(*) FROM Meed_Projects WHERE ScrapeStatus = 'Done');
                DECLARE @totalFailed INT = (SELECT COUNT(*) FROM Meed_Projects WHERE ScrapeStatus = 'Failed');

                IF EXISTS (SELECT 1 FROM Meed_ScraperState WHERE JobName = @JobName)
                BEGIN
                    UPDATE Meed_ScraperState
                    SET CurrentPageNumber = @PageNumber,
                        IsCompleted = @IsCompleted,
                        TotalCompletedProjects = @totalDone,
                        TotalFailedProjects = @totalFailed,
                        IsRunning = 1,
                        UpdatedAt = GETUTCDATE()
                    WHERE JobName = @JobName;
                END
                ELSE
                BEGIN
                    INSERT INTO Meed_ScraperState (JobName, TargetUrl, PartitionKey, CurrentPageNumber, IsCompleted, TotalCompletedProjects, TotalFailedProjects, IsRunning, LastRunStartedAt, UpdatedAt)
                    VALUES (@JobName, @PartitionKey, @PartitionKey, @PageNumber, @IsCompleted, @totalDone, @totalFailed, 1, GETUTCDATE(), GETUTCDATE());
                END;";
            await conn.ExecuteAsync(sql, new 
            { 
                JobName = $"Partition_{partitionKey}", 
                PartitionKey = partitionKey, 
                PageNumber = pageNumber, 
                IsCompleted = isCompleted ? 1 : 0 
            });
        }, $"SavePartitionProgress({partitionKey})");
    }

    public async Task UpdateScraperStateAsync(string jobName, int currentPage, int sessionCompletedCount = 0, int sessionFailedCount = 0)
    {
        await ExecuteDualAsync(async conn =>
        {
            var sql = @"
                DECLARE @totalDone INT = (SELECT COUNT(*) FROM Meed_Projects WHERE ScrapeStatus = 'Done');
                DECLARE @totalFailed INT = (SELECT COUNT(*) FROM Meed_Projects WHERE ScrapeStatus = 'Failed');

                IF EXISTS (SELECT 1 FROM Meed_ScraperState WHERE JobName = @JobName)
                BEGIN
                    UPDATE Meed_ScraperState
                    SET CurrentPageNumber = @CurrentPage,
                        TotalCompletedProjects = @totalDone,
                        TotalFailedProjects = @totalFailed,
                        IsRunning = 1,
                        UpdatedAt = GETUTCDATE()
                    WHERE JobName = @JobName;
                END
                ELSE
                BEGIN
                    INSERT INTO Meed_ScraperState (JobName, TargetUrl, CurrentPageNumber, TotalCompletedProjects, TotalFailedProjects, IsRunning, LastRunStartedAt, UpdatedAt)
                    VALUES (@JobName, 'SearchUrl', @CurrentPage, @totalDone, @totalFailed, 1, GETUTCDATE(), GETUTCDATE());
                END;";
            await conn.ExecuteAsync(sql, new { JobName = jobName, CurrentPage = currentPage });
        }, $"UpdateScraperState({jobName})");
    }

    public async Task<int> InsertRunLogAsync(string runId, string triggerType, int workers)
    {
        int primaryId = 0;
        using (var liveConn = GetConnection())
        {
            var sql = @"
                INSERT INTO Meed_ScraperRunLogs (RunId, TriggerType, StartedAt, WorkersCount, FinalStatus)
                OUTPUT INSERTED.Id
                VALUES (@RunId, @TriggerType, GETUTCDATE(), @Workers, 'In Process');";
            primaryId = await liveConn.ExecuteScalarAsync<int>(sql, new { RunId = runId, TriggerType = triggerType, Workers = workers });
        }

        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    var sql = @"
                        INSERT INTO Meed_ScraperRunLogs (RunId, TriggerType, StartedAt, WorkersCount, FinalStatus)
                        VALUES (@RunId, @TriggerType, GETUTCDATE(), @Workers, 'In Process');";
                    await localConn.ExecuteAsync(sql, new { RunId = runId, TriggerType = triggerType, Workers = workers });
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning("⚠️ [DUAL-WRITE] Failed to mirror run log start to local DB: {Msg}", ex.Message);
                }
            }
        }

        return primaryId;
    }

    public async Task CompleteRunLogAsync(
        string runId, 
        int durationSeconds, 
        int totalDiscovered, 
        int totalSaved, 
        int totalSkipped, 
        int totalFailed, 
        int totalHealed, 
        string finalStatus, 
        string? datesCapturedSummary)
    {
        await ExecuteDualAsync(async conn =>
        {
            var sql = @"
                UPDATE Meed_ScraperRunLogs
                SET CompletedAt = GETUTCDATE(),
                    DurationSeconds = @DurationSeconds,
                    TotalDiscovered = @TotalDiscovered,
                    TotalSaved = @TotalSaved,
                    TotalSkipped = @TotalSkipped,
                    TotalFailed = @TotalFailed,
                    TotalHealed = @TotalHealed,
                    FinalStatus = @FinalStatus,
                    DatesCapturedSummary = @DatesCapturedSummary
                WHERE RunId = @RunId;";
            await conn.ExecuteAsync(sql, new
            {
                RunId = runId,
                DurationSeconds = durationSeconds,
                TotalDiscovered = totalDiscovered,
                TotalSaved = totalSaved,
                TotalSkipped = totalSkipped,
                TotalFailed = totalFailed,
                TotalHealed = totalHealed,
                FinalStatus = finalStatus,
                DatesCapturedSummary = datesCapturedSummary
            });
        }, $"CompleteRunLog({runId})");
    }

    public async Task<IEnumerable<dynamic>> GetRecentRunLogsAsync(int count = 10)
    {
        using var conn = GetConnection();
        return await conn.QueryAsync(@"
            SELECT TOP (@Count) *
            FROM Meed_ScraperRunLogs
            ORDER BY Id DESC", new { Count = count });
    }

    // -------------------------------------------------------------------------
    // SMART 6-WORKER ENGINE: HISTORICAL RESUME CHECKPOINT
    // -------------------------------------------------------------------------
    /// <summary>
    /// Returns the page number where historical scraping should resume.
    /// Finds the minimum page number that still has unfinished projects.
    /// Falls back to max completed page + 1 if all are Done.
    /// </summary>
    public async Task<int> GetHistoricalResumePageAsync()
    {
        try
        {
            using var conn = GetConnection();
            await conn.OpenAsync();

            // First: find the earliest page that still has incomplete projects
            var earliestPending = await conn.QueryFirstOrDefaultAsync<int?>(@"
                SELECT MIN(PageNumberDiscovered)
                FROM Meed_Projects
                WHERE ScrapeStatus <> 'Done'
                  AND PageNumberDiscovered IS NOT NULL
                  AND PageNumberDiscovered > 0");

            if (earliestPending.HasValue && earliestPending.Value > 0)
                return earliestPending.Value;

            // Second: resume right after the highest completed page
            var maxDonePage = await conn.QueryFirstOrDefaultAsync<int?>(@"
                SELECT MAX(PageNumberDiscovered)
                FROM Meed_Projects
                WHERE ScrapeStatus = 'Done'");

            // Third: check saved checkpoint in state table
            var statePage = await conn.QueryFirstOrDefaultAsync<int?>(@"
                SELECT CurrentPageNumber
                FROM Meed_ScraperState
                WHERE JobName = 'HistoricalScrape'");

            var resumePage = Math.Max(maxDonePage ?? 1, statePage ?? 1);
            return Math.Max(resumePage, 1);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("⚠️ GetHistoricalResumePageAsync failed: {Msg}", ex.Message);
            return 1;
        }
    }

    // -------------------------------------------------------------------------
    // SMART 6-WORKER ENGINE: ENRICHMENT — FIND PROJECTS WITH MISSING CONTACTS
    // -------------------------------------------------------------------------
    /// <summary>
    /// Returns up to batchSize projects whose stakeholders have empty Phone AND Email.
    /// Only targets projects that are fully scraped (ScrapeStatus = 'Done').
    /// </summary>
    public async Task<List<MeedProjectRecord>> GetProjectsWithMissingContactsAsync(int batchSize = 100)
    {
        try
        {
            using var conn = GetConnection();
            var sql = @"
                SELECT DISTINCT TOP (@BatchSize)
                    p.Id, p.MeedProjectId,
                    p.ProjectName,
                    p.MeedUrl,
                    p.Country,
                    p.Industry,
                    p.LastUpdatedOn,
                    p.NetValue,
                    p.ScrapeStatus
                FROM Meed_Projects p
                INNER JOIN Meed_Stakeholders s ON s.ProjectId = p.Id
                WHERE p.ScrapeStatus = 'Done'
                  AND (ISNULL(s.Phone, '') = '' AND ISNULL(s.Email, '') = '')
                ORDER BY p.Id ASC";
            var results = await conn.QueryAsync<MeedProjectRecord>(sql, new { BatchSize = batchSize });
            return results.AsList();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("⚠️ GetProjectsWithMissingContactsAsync failed: {Msg}", ex.Message);
            return new List<MeedProjectRecord>();
        }
    }

    // -------------------------------------------------------------------------
    // SMART 6-WORKER ENGINE: ENRICHMENT — NON-DESTRUCTIVE CONTACT PATCH
    // -------------------------------------------------------------------------
    /// <summary>
    /// Patches Phone, Email, Website on existing Meed_Stakeholders rows where currently empty.
    /// Matches by ProjectId + CompanyName. Does NOT delete or re-insert rows.
    /// Dual-writes to both Live and Local DB.
    /// Returns number of stakeholder rows actually updated.
    /// </summary>
    public async Task<int> PatchStakeholderContactsAsync(long meedProjectId, List<MeedStakeholderRecord> freshStakeholders)
    {
        if (freshStakeholders == null || freshStakeholders.Count == 0) return 0;

        var totalPatched = 0;

        async Task<int> PatchOnConnection(SqlConnection conn)
        {
            await conn.OpenAsync();

            // Get internal project Id
            var internalId = await conn.QueryFirstOrDefaultAsync<int?>(
                "SELECT Id FROM Meed_Projects WHERE MeedProjectId = @MeedProjectId",
                new { MeedProjectId = meedProjectId });

            if (!internalId.HasValue || internalId.Value <= 0) return 0;

            int patched = 0;
            foreach (var fresh in freshStakeholders)
            {
                // Only patch if there is actual data to fill
                var hasPhone = !string.IsNullOrWhiteSpace(fresh.Phone);
                var hasEmail = !string.IsNullOrWhiteSpace(fresh.Email);
                var hasWebsite = !string.IsNullOrWhiteSpace(fresh.Website);

                if (!hasPhone && !hasEmail && !hasWebsite) continue;

                var affected = await conn.ExecuteAsync(@"
                    UPDATE Meed_Stakeholders
                    SET Phone   = CASE WHEN ISNULL(Phone,   '') = '' AND @Phone   <> '' THEN @Phone   ELSE Phone   END,
                        Email   = CASE WHEN ISNULL(Email,   '') = '' AND @Email   <> '' THEN @Email   ELSE Email   END,
                        Website = CASE WHEN ISNULL(Website, '') = '' AND @Website <> '' THEN @Website ELSE Website END
                    WHERE ProjectId = @ProjectId
                      AND CompanyName = @CompanyName
                      AND (ISNULL(Phone, '') = '' OR ISNULL(Email, '') = '' OR ISNULL(Website, '') = '')",
                    new
                    {
                        ProjectId   = internalId.Value,
                        CompanyName = fresh.CompanyName,
                        Phone       = fresh.Phone   ?? "",
                        Email       = fresh.Email   ?? "",
                        Website     = fresh.Website ?? ""
                    });

                patched += affected;
            }
            return patched;
        }

        // Primary (live server)
        try
        {
            using var liveConn = GetConnection();
            totalPatched = await PatchOnConnection(liveConn);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "❌ [ENRICH] PatchStakeholderContactsAsync failed on live DB for #{Id}: {Msg}", meedProjectId, ex.Message);
        }

        // Mirror (local DB)
        var localConn = GetLocalConnection();
        if (localConn != null)
        {
            using (localConn)
            {
                try
                {
                    await PatchOnConnection(localConn);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning("⚠️ [ENRICH LOCAL] PatchStakeholderContactsAsync failed on local DB: {Msg}", ex.Message);
                }
            }
        }

        return totalPatched;
    }
}


