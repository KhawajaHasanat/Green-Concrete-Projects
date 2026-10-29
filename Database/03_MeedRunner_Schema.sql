-- =====================================================================
-- MEED PROJECT INTELLIGENCE DATABASE SCHEMA (MeedRunner)
-- Zero-Data Setup Script (Projects, Stakeholders, Scraper State)
-- =====================================================================

IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'MeedRunner')
BEGIN
    CREATE DATABASE [MeedRunner];
END
GO

USE [MeedRunner];
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Market_Company_Matches')
BEGIN
CREATE TABLE [Market_Company_Matches] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [CustomerCode] varchar(50) NOT NULL,
    [CustomerName] nvarchar(255) NOT NULL,
    [MeedCompanyName] nvarchar(255) NOT NULL,
    [Country] varchar(10) NOT NULL,
    [MatchType] varchar(50) NOT NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Market_Company_Matches] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Market_Internal_Customers')
BEGIN
CREATE TABLE [Market_Internal_Customers] (
    [CustomerCode] varchar(50) NOT NULL,
    [CustomerName] nvarchar(255) NOT NULL,
    [CleanCustomerName] nvarchar(255) NOT NULL,
    [Country] varchar(10) NOT NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    [UpdatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Market_Internal_Customers] PRIMARY KEY CLUSTERED ([CustomerCode])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Market_Internal_Projects')
BEGIN
CREATE TABLE [Market_Internal_Projects] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ProjectCode] nvarchar(100) NOT NULL,
    [CustomerCode] varchar(50) NOT NULL,
    [ProjectName] nvarchar(500) NOT NULL,
    [CleanProjectName] nvarchar(500) NOT NULL,
    [Country] varchar(10) NOT NULL,
    [ProjectLocation] nvarchar(255) NULL,
    [MainSupplyLocation] nvarchar(255) NULL,
    [TotalProjectQty] decimal(18,2) NULL,
    [StartDate] datetime NULL,
    [Duration] nvarchar(255) NULL,
    [ClientName] nvarchar(255) NULL,
    [ConsultantName] nvarchar(255) NULL,
    [SalesPerson] nvarchar(255) NULL,
    [EnquiryType] nvarchar(255) NULL,
    [PayTerm] nvarchar(100) NULL,
    [PossibilityToSuccess] nvarchar(100) NULL,
    [BDMName] nvarchar(255) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    [OrderQty] decimal(18,2) NULL,
    [SuppliedQty] decimal(18,2) NULL,
    [BalanceQty] decimal(18,2) NULL,
    [Address] nvarchar(500) NULL,
    [UpdatedAt] datetime NULL,
    CONSTRAINT [PK_Market_Internal_Projects] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Capacities')
BEGIN
CREATE TABLE [Meed_Capacities] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ProjectId] int NOT NULL,
    [MetricType] nvarchar(MAX) NOT NULL,
    [CapacityValue] nvarchar(MAX) NOT NULL,
    [Details] nvarchar(MAX) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Meed_Capacities] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_PotentialBidders')
BEGIN
CREATE TABLE [Meed_PotentialBidders] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ProjectId] int NOT NULL,
    [BidderType] nvarchar(MAX) NOT NULL,
    [CompanyName] nvarchar(MAX) NOT NULL,
    [Phone] nvarchar(MAX) NULL,
    [Country] nvarchar(MAX) NULL,
    [BidStatus] nvarchar(MAX) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Meed_PotentialBidders] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ProjectMilestones')
BEGIN
CREATE TABLE [Meed_ProjectMilestones] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ProjectId] int NOT NULL,
    [MilestoneName] nvarchar(MAX) NOT NULL,
    [MilestoneDate] nvarchar(MAX) NULL,
    [Stage] nvarchar(MAX) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Meed_ProjectMilestones] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Projects')
BEGIN
CREATE TABLE [Meed_Projects] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [MeedProjectId] bigint NOT NULL,
    [ProjectName] nvarchar(MAX) NOT NULL,
    [MeedUrl] nvarchar(MAX) NULL,
    [Country] nvarchar(MAX) NULL,
    [CityTown] nvarchar(MAX) NULL,
    [LocationData] nvarchar(MAX) NULL,
    [Industry] nvarchar(MAX) NULL,
    [Sector] nvarchar(MAX) NULL,
    [SubSector] nvarchar(MAX) NULL,
    [ProfileType] nvarchar(MAX) NULL,
    [ContractType] nvarchar(MAX) NULL,
    [FacilityType] nvarchar(MAX) NULL,
    [TerrainType] nvarchar(MAX) NULL,
    [Stage] nvarchar(MAX) NULL,
    [Status] nvarchar(MAX) NULL,
    [ProgressPercent] decimal(5,2) NULL DEFAULT ((0)),
    [EstimatedBudgetValue] decimal(18,2) NULL,
    [ProjectValue] decimal(18,2) NULL,
    [NetValue] decimal(18,2) NULL,
    [CashSpent] decimal(18,2) NULL,
    [Description] nvarchar(MAX) NULL,
    [ScopeOfWork] nvarchar(MAX) NULL,
    [ScrapeStatus] nvarchar(50) NOT NULL DEFAULT ('Started'),
    [ErrorMessage] nvarchar(MAX) NULL,
    [RetryCount] int NOT NULL DEFAULT ((0)),
    [PageNumberDiscovered] int NULL,
    [LastUpdatedOn] nvarchar(MAX) NULL,
    [FirstDiscoveredAt] datetime NOT NULL DEFAULT (getutcdate()),
    [LastScrapedAt] datetime NULL,
    [PartitionDiscovered] nvarchar(100) NULL,
    CONSTRAINT [PK_Meed_Projects] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_RelatedPackages')
BEGIN
CREATE TABLE [Meed_RelatedPackages] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ProjectId] int NOT NULL,
    [PackageName] nvarchar(MAX) NOT NULL,
    [Stage] nvarchar(MAX) NULL,
    [PackageValue] nvarchar(MAX) NULL,
    [MainContractor] nvarchar(MAX) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Meed_RelatedPackages] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ScraperRunLogs')
BEGIN
CREATE TABLE [Meed_ScraperRunLogs] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [RunId] nvarchar(100) NOT NULL,
    [TriggerType] nvarchar(50) NOT NULL,
    [StartedAt] datetime NOT NULL,
    [CompletedAt] datetime NULL,
    [DurationSeconds] int NOT NULL DEFAULT ((0)),
    [WorkersCount] int NOT NULL DEFAULT ((5)),
    [TotalDiscovered] int NOT NULL DEFAULT ((0)),
    [TotalSaved] int NOT NULL DEFAULT ((0)),
    [TotalSkipped] int NOT NULL DEFAULT ((0)),
    [TotalFailed] int NOT NULL DEFAULT ((0)),
    [TotalHealed] int NOT NULL DEFAULT ((0)),
    [FinalStatus] nvarchar(50) NOT NULL DEFAULT ('In Process'),
    [DatesCapturedSummary] nvarchar(MAX) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Meed_ScraperRunLogs] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ScraperState')
BEGIN
CREATE TABLE [Meed_ScraperState] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [JobName] nvarchar(100) NOT NULL,
    [TargetUrl] nvarchar(MAX) NOT NULL,
    [CurrentPageNumber] int NOT NULL DEFAULT ((1)),
    [PageSize] int NOT NULL DEFAULT ((100)),
    [TotalProjectsCount] int NOT NULL DEFAULT ((0)),
    [TotalPagesCount] int NOT NULL DEFAULT ((0)),
    [TotalCompletedProjects] int NOT NULL DEFAULT ((0)),
    [TotalFailedProjects] int NOT NULL DEFAULT ((0)),
    [IsRunning] bit NOT NULL DEFAULT ((0)),
    [LastRunStartedAt] datetime NULL,
    [LastRunCompletedAt] datetime NULL,
    [UpdatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    [IsCompleted] bit NOT NULL DEFAULT ((0)),
    [PartitionKey] nvarchar(100) NULL,
    CONSTRAINT [PK_Meed_ScraperState] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Stakeholders')
BEGIN
CREATE TABLE [Meed_Stakeholders] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ProjectId] int NOT NULL,
    [RoleCategory] nvarchar(MAX) NOT NULL,
    [CompanyName] nvarchar(MAX) NOT NULL,
    [ContactPerson] nvarchar(MAX) NULL,
    [Designation] nvarchar(MAX) NULL,
    [Phone] nvarchar(MAX) NULL,
    [Email] nvarchar(MAX) NULL,
    [Website] nvarchar(MAX) NULL,
    [Location] nvarchar(MAX) NULL,
    [CreatedAt] datetime NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_Meed_Stakeholders] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

