using System;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MeedScraper.Data;

public class DatabaseInitializer
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(IConfiguration configuration, ILogger<DatabaseInitializer> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        var targets = new List<(string Name, string ConnStr)>();
        var liveStr = _configuration.GetConnectionString("MeedRunnerDb")
            ?? _configuration.GetConnectionString("MeedRunnerDb_Server");
        if (!string.IsNullOrWhiteSpace(liveStr))
            targets.Add(("Live Server", liveStr));

        var localStr = _configuration.GetConnectionString("MeedRunnerDb_Local")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;TrustServerCertificate=True;";
        if (!string.IsNullOrWhiteSpace(localStr) && !localStr.Equals(liveStr, StringComparison.OrdinalIgnoreCase))
            targets.Add(("Local Database", localStr));

        foreach (var (name, connStr) in targets)
        {
            try
            {
                await InitializeTargetAsync(name, connStr);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("⚠️ Could not verify/initialize {Name}: {Msg}", name, ex.Message);
            }
        }
    }

    private async Task InitializeTargetAsync(string targetName, string rawConnStr)
    {
        var masterConnBuilder = new SqlConnectionStringBuilder(rawConnStr)
        {
            InitialCatalog = "master"
        };

        _logger.LogInformation("Connecting to SQL Server master ({Target}) to ensure 'MeedRunner' database exists...", targetName);
        using (var masterConn = new SqlConnection(masterConnBuilder.ConnectionString))
        {
            await masterConn.OpenAsync();
            var dbExists = await masterConn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM sys.databases WHERE name = N'MeedRunner'");
            
            if (dbExists == 0)
            {
                _logger.LogInformation("Creating database 'MeedRunner' on {Target}...", targetName);
                System.IO.Directory.CreateDirectory("D:\\MeedDatabase");
                var createDbSql = @"
                    CREATE DATABASE MeedRunner 
                    ON (NAME = 'MeedRunner', FILENAME = 'D:\\MeedDatabase\\MeedRunner.mdf') 
                    LOG ON (NAME = 'MeedRunner_log', FILENAME = 'D:\\MeedDatabase\\MeedRunner_log.ldf');";
                await masterConn.ExecuteAsync(createDbSql);
            }
        }

        _logger.LogInformation("Creating/Verifying tables in 'MeedRunner' ({Target})...", targetName);
        using (var conn = new SqlConnection(rawConnStr))
        {
            await conn.OpenAsync();

            var createTablesSql = @"
                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ScraperState')
                BEGIN
                    CREATE TABLE Meed_ScraperState (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        JobName NVARCHAR(100) NOT NULL UNIQUE,
                        TargetUrl NVARCHAR(MAX) NOT NULL,
                        CurrentPageNumber INT NOT NULL DEFAULT 1,
                        PageSize INT NOT NULL DEFAULT 100,
                        TotalProjectsCount INT NOT NULL DEFAULT 0,
                        TotalPagesCount INT NOT NULL DEFAULT 0,
                        TotalCompletedProjects INT NOT NULL DEFAULT 0,
                        TotalFailedProjects INT NOT NULL DEFAULT 0,
                        IsRunning BIT NOT NULL DEFAULT 0,
                        LastRunStartedAt DATETIME NULL,
                        LastRunCompletedAt DATETIME NULL,
                        UpdatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Projects')
                BEGIN
                    CREATE TABLE Meed_Projects (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        MeedProjectId BIGINT NOT NULL UNIQUE,
                        ProjectName NVARCHAR(500) NOT NULL,
                        MeedUrl NVARCHAR(1000) NULL,
                        Country NVARCHAR(100) NULL,
                        CityTown NVARCHAR(100) NULL,
                        LocationData NVARCHAR(500) NULL,
                        Industry NVARCHAR(100) NULL,
                        Sector NVARCHAR(100) NULL,
                        SubSector NVARCHAR(100) NULL,
                        ProfileType NVARCHAR(100) NULL,
                        ContractType NVARCHAR(100) NULL,
                        FacilityType NVARCHAR(100) NULL,
                        TerrainType NVARCHAR(100) NULL,
                        Stage NVARCHAR(100) NULL,
                        Status NVARCHAR(100) NULL,
                        ProgressPercent DECIMAL(5,2) DEFAULT 0,
                        EstimatedBudgetValue DECIMAL(18,2) NULL,
                        ProjectValue DECIMAL(18,2) NULL,
                        NetValue DECIMAL(18,2) NULL,
                        CashSpent DECIMAL(18,2) NULL,
                        Description NVARCHAR(MAX) NULL,
                        ScopeOfWork NVARCHAR(MAX) NULL,
                        ScrapeStatus NVARCHAR(50) NOT NULL DEFAULT 'Started',
                        ErrorMessage NVARCHAR(MAX) NULL,
                        RetryCount INT NOT NULL DEFAULT 0,
                        PageNumberDiscovered INT NULL,
                        LastUpdatedOn NVARCHAR(50) NULL,
                        FirstDiscoveredAt DATETIME NOT NULL DEFAULT GETUTCDATE(),
                        LastScrapedAt DATETIME NULL
                    );

                    CREATE INDEX IX_Meed_Projects_Status ON Meed_Projects (ScrapeStatus);
                    CREATE INDEX IX_Meed_Projects_MeedId ON Meed_Projects (MeedProjectId);
                END;

                -- Schema migrations for State and Project checkpoints
                IF COL_LENGTH('Meed_ScraperState', 'IsCompleted') IS NULL
                BEGIN
                    ALTER TABLE Meed_ScraperState ADD IsCompleted BIT NOT NULL DEFAULT 0;
                END;

                IF COL_LENGTH('Meed_ScraperState', 'PartitionKey') IS NULL
                BEGIN
                    ALTER TABLE Meed_ScraperState ADD PartitionKey NVARCHAR(100) NULL;
                END;

                IF COL_LENGTH('Meed_Projects', 'PartitionDiscovered') IS NULL
                BEGIN
                    ALTER TABLE Meed_Projects ADD PartitionDiscovered NVARCHAR(100) NULL;
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ProjectMilestones')
                BEGIN
                    CREATE TABLE Meed_ProjectMilestones (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
                        MilestoneName NVARCHAR(MAX) NOT NULL,
                        MilestoneDate NVARCHAR(MAX) NULL,
                        Stage NVARCHAR(MAX) NULL,
                        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Stakeholders')
                BEGIN
                    CREATE TABLE Meed_Stakeholders (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
                        RoleCategory NVARCHAR(MAX) NOT NULL,
                        CompanyName NVARCHAR(MAX) NOT NULL,
                        ContactPerson NVARCHAR(MAX) NULL,
                        Designation NVARCHAR(MAX) NULL,
                        Phone NVARCHAR(MAX) NULL,
                        Email NVARCHAR(MAX) NULL,
                        Website NVARCHAR(MAX) NULL,
                        Location NVARCHAR(MAX) NULL,
                        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_PotentialBidders')
                BEGIN
                    CREATE TABLE Meed_PotentialBidders (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
                        BidderType NVARCHAR(MAX) NOT NULL,
                        CompanyName NVARCHAR(MAX) NOT NULL,
                        Phone NVARCHAR(MAX) NULL,
                        Country NVARCHAR(MAX) NULL,
                        BidStatus NVARCHAR(MAX) NULL,
                        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Capacities')
                BEGIN
                    CREATE TABLE Meed_Capacities (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
                        MetricType NVARCHAR(MAX) NOT NULL,
                        CapacityValue NVARCHAR(MAX) NOT NULL,
                        Details NVARCHAR(MAX) NULL,
                        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_RelatedPackages')
                BEGIN
                    CREATE TABLE Meed_RelatedPackages (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
                        PackageName NVARCHAR(MAX) NOT NULL,
                        Stage NVARCHAR(MAX) NULL,
                        PackageValue DECIMAL(18,2) NULL,
                        MainContractor NVARCHAR(MAX) NULL,
                        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                END;

                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ScraperRunLogs')
                BEGIN
                    CREATE TABLE Meed_ScraperRunLogs (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        RunId NVARCHAR(100) NOT NULL,
                        TriggerType NVARCHAR(50) NOT NULL,
                        StartedAt DATETIME NOT NULL,
                        CompletedAt DATETIME NULL,
                        DurationSeconds INT NOT NULL DEFAULT 0,
                        WorkersCount INT NOT NULL DEFAULT 5,
                        TotalDiscovered INT NOT NULL DEFAULT 0,
                        TotalSaved INT NOT NULL DEFAULT 0,
                        TotalSkipped INT NOT NULL DEFAULT 0,
                        TotalFailed INT NOT NULL DEFAULT 0,
                        TotalHealed INT NOT NULL DEFAULT 0,
                        FinalStatus NVARCHAR(50) NOT NULL DEFAULT 'In Process',
                        DatesCapturedSummary NVARCHAR(MAX) NULL,
                        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_Meed_RunLogs_RunId ON Meed_ScraperRunLogs (RunId);
                END;
            ";

            await conn.ExecuteAsync(createTablesSql);
            _logger.LogInformation("Database 'MeedRunner' schema initialized successfully.");
        }
    }
}
