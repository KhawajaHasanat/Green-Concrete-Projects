-- =====================================================================
-- GREEN CONCRETE ENTERPRISE ECOSYSTEM - MASTER DATABASE SETUP SCRIPT
-- Creates All 3 Databases: CRMLeads, WhatsAppDb, MeedRunner
-- Pure Schema & Default Roles/Admin Seed - ZERO Customer Data
-- =====================================================================

-- =====================================================================
-- GREEN CONCRETE CRM & LEADS DATABASE SCHEMA (CRMLeads)
-- Zero-Data Setup Script (Tables, Keys, Constraints, Identity)
-- =====================================================================

IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'CRMLeads')
BEGIN
    CREATE DATABASE [CRMLeads];
END
GO

USE [CRMLeads];
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Activities')
BEGIN
CREATE TABLE [Activities] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [LeadId] int NOT NULL,
    [AssignedToId] int NULL,
    [Type] int NOT NULL,
    [Subject] nvarchar(500) NOT NULL,
    [Description] nvarchar(MAX) NULL,
    [DueDate] datetime2 NULL,
    [CompletedDate] datetime2 NULL,
    [IsCompleted] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Activities] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'AggregatedCounter')
BEGIN
CREATE TABLE [AggregatedCounter] (
    [Key] nvarchar(100) NOT NULL,
    [Value] bigint NOT NULL,
    [ExpireAt] datetime NULL,
    CONSTRAINT [PK_AggregatedCounter] PRIMARY KEY CLUSTERED ([Key])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'AppUsers')
BEGIN
CREATE TABLE [AppUsers] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [Email] nvarchar(256) NOT NULL,
    [PasswordHash] nvarchar(MAX) NOT NULL,
    [FirstName] nvarchar(100) NOT NULL,
    [LastName] nvarchar(100) NOT NULL,
    [Role] int NOT NULL,
    [IsActive] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    [LastLoginAt] datetime2 NULL,
    [AllowedPages] nvarchar(MAX) NULL,
    CONSTRAINT [PK_AppUsers] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Companies')
BEGIN
CREATE TABLE [Companies] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [Name] nvarchar(500) NOT NULL,
    [CRNumber] nvarchar(450) NULL,
    [VatNumber] nvarchar(450) NULL,
    [TaxCategory] nvarchar(MAX) NULL,
    [Size] int NOT NULL,
    [Industry] nvarchar(MAX) NULL,
    [Country] nvarchar(3) NOT NULL,
    [Address] nvarchar(MAX) NULL,
    [City] nvarchar(MAX) NULL,
    [Website] nvarchar(MAX) NULL,
    [Phone] nvarchar(50) NULL,
    [Email] nvarchar(MAX) NULL,
    [IsExistingCustomer] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Companies] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Contacts')
BEGIN
CREATE TABLE [Contacts] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [CompanyId] int NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Role] int NOT NULL,
    [Phone] nvarchar(50) NULL,
    [Email] nvarchar(256) NULL,
    [WhatsAppNumber] nvarchar(MAX) NULL,
    [Title] nvarchar(MAX) NULL,
    [Department] nvarchar(MAX) NULL,
    [IsPrimary] bit NOT NULL,
    [ConsentGiven] bit NOT NULL,
    [ConsentDate] datetime2 NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    [TenderNumber] nvarchar(100) NULL,
    CONSTRAINT [PK_Contacts] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Contracts')
BEGIN
CREATE TABLE [Contracts] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [QuotationId] int NOT NULL,
    [Number] nvarchar(450) NOT NULL,
    [SignedDate] datetime2 NOT NULL,
    [Value] decimal(18,2) NOT NULL,
    [Status] nvarchar(MAX) NOT NULL,
    [StartDate] datetime2 NULL,
    [EndDate] datetime2 NULL,
    [Notes] nvarchar(MAX) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Contracts] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Counter')
BEGIN
CREATE TABLE [Counter] (
    [Key] nvarchar(100) NOT NULL,
    [Value] int NOT NULL,
    [ExpireAt] datetime NULL,
    [Id] bigint IDENTITY(1,1) NOT NULL,
    CONSTRAINT [PK_Counter] PRIMARY KEY CLUSTERED ([Key], [Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Documents')
BEGIN
CREATE TABLE [Documents] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [LinkedEntityType] nvarchar(450) NOT NULL,
    [LinkedEntityId] int NOT NULL,
    [FileName] nvarchar(500) NOT NULL,
    [FilePath] nvarchar(MAX) NOT NULL,
    [ContentType] nvarchar(MAX) NULL,
    [FileSizeBytes] bigint NOT NULL,
    [Description] nvarchar(MAX) NULL,
    [UploadedByUserId] int NULL,
    [UploadedAt] datetime2 NOT NULL,
    [LeadId] int NULL,
    [ProjectId] int NULL,
    CONSTRAINT [PK_Documents] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'EmailLogs')
BEGIN
CREATE TABLE [EmailLogs] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [LeadId] int NULL,
    [ContactId] int NULL,
    [TemplateId] int NULL,
    [SentByUserId] int NOT NULL,
    [ToEmail] nvarchar(256) NOT NULL,
    [ToName] nvarchar(200) NULL,
    [Subject] nvarchar(500) NOT NULL,
    [HtmlBody] nvarchar(MAX) NOT NULL,
    [Status] nvarchar(50) NOT NULL DEFAULT ('Sent'),
    [ErrorMessage] nvarchar(2000) NULL,
    [SentAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [FromEmail] nvarchar(256) NULL,
    [FromName] nvarchar(200) NULL,
    CONSTRAINT [PK_EmailLogs] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'EmailTemplates')
BEGIN
CREATE TABLE [EmailTemplates] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Subject] nvarchar(500) NOT NULL,
    [HtmlBody] nvarchar(MAX) NOT NULL,
    [Category] nvarchar(100) NULL,
    [PlaceholderHints] nvarchar(MAX) NULL,
    [IsActive] bit NOT NULL DEFAULT ((1)),
    [CreatedByUserId] int NOT NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [UpdatedAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    CONSTRAINT [PK_EmailTemplates] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Hash')
BEGIN
CREATE TABLE [Hash] (
    [Key] nvarchar(100) NOT NULL,
    [Field] nvarchar(100) NOT NULL,
    [Value] nvarchar(MAX) NULL,
    [ExpireAt] datetime2 NULL,
    CONSTRAINT [PK_Hash] PRIMARY KEY CLUSTERED ([Key], [Field])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Job')
BEGIN
CREATE TABLE [Job] (
    [Id] bigint IDENTITY(1,1) NOT NULL,
    [StateId] bigint NULL,
    [StateName] nvarchar(20) NULL,
    [InvocationData] nvarchar(MAX) NOT NULL,
    [Arguments] nvarchar(MAX) NOT NULL,
    [CreatedAt] datetime NOT NULL,
    [ExpireAt] datetime NULL,
    CONSTRAINT [PK_Job] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'JobParameter')
BEGIN
CREATE TABLE [JobParameter] (
    [JobId] bigint NOT NULL,
    [Name] nvarchar(40) NOT NULL,
    [Value] nvarchar(MAX) NULL,
    CONSTRAINT [PK_JobParameter] PRIMARY KEY CLUSTERED ([JobId], [Name])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'JobQueue')
BEGIN
CREATE TABLE [JobQueue] (
    [Id] bigint IDENTITY(1,1) NOT NULL,
    [JobId] bigint NOT NULL,
    [Queue] nvarchar(50) NOT NULL,
    [FetchedAt] datetime NULL,
    CONSTRAINT [PK_JobQueue] PRIMARY KEY CLUSTERED ([Queue], [Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Leads')
BEGIN
CREATE TABLE [Leads] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [CompanyId] int NULL,
    [ContactId] int NULL,
    [ProjectId] int NULL,
    [AssignedToId] int NULL,
    [RawLeadPayloadId] int NULL,
    [Source] int NOT NULL,
    [SourceDetail] nvarchar(MAX) NULL,
    [Stage] int NOT NULL,
    [Score] int NOT NULL,
    [Notes] nvarchar(MAX) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    [LastActivityAt] datetime2 NULL,
    [SlaDeadline] datetime2 NULL,
    [IsEscalated] bit NOT NULL,
    CONSTRAINT [PK_Leads] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'LeadStageHistories')
BEGIN
CREATE TABLE [LeadStageHistories] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [LeadId] int NOT NULL,
    [FromStage] int NULL,
    [ToStage] int NOT NULL,
    [ChangedAt] datetime2 NOT NULL,
    [ChangedByUserId] int NULL,
    [Notes] nvarchar(MAX) NULL,
    [Trigger] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_LeadStageHistories] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'List')
BEGIN
CREATE TABLE [List] (
    [Id] bigint IDENTITY(1,1) NOT NULL,
    [Key] nvarchar(100) NOT NULL,
    [Value] nvarchar(MAX) NULL,
    [ExpireAt] datetime NULL,
    CONSTRAINT [PK_List] PRIMARY KEY CLUSTERED ([Key], [Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Opportunities')
BEGIN
CREATE TABLE [Opportunities] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [LeadId] int NOT NULL,
    [Name] nvarchar(MAX) NOT NULL,
    [Value] decimal(18,2) NULL,
    [EstimatedVolume] decimal(18,2) NULL,
    [Stage] nvarchar(MAX) NOT NULL,
    [CloseDate] datetime2 NULL,
    [Probability] decimal(5,2) NULL,
    [LostReason] nvarchar(MAX) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Opportunities] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Projects')
BEGIN
CREATE TABLE [Projects] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [CompanyId] int NOT NULL,
    [Name] nvarchar(500) NOT NULL,
    [Type] int NOT NULL,
    [Stage] int NOT NULL,
    [EstimatedValue] decimal(18,2) NULL,
    [EstimatedVolume] decimal(18,2) NULL,
    [StartDate] datetime2 NULL,
    [EndDate] datetime2 NULL,
    [SiteRegion] nvarchar(MAX) NULL,
    [SiteAddress] nvarchar(MAX) NULL,
    [SiteLatitude] float NULL,
    [SiteLongitude] float NULL,
    [TenderNumber] nvarchar(MAX) NULL,
    [Description] nvarchar(MAX) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    [Country] nvarchar(50) NULL,
    CONSTRAINT [PK_Projects] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Quotations')
BEGIN
CREATE TABLE [Quotations] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [OpportunityId] int NOT NULL,
    [Number] nvarchar(450) NOT NULL,
    [Date] datetime2 NOT NULL,
    [ValidUntil] datetime2 NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [Status] nvarchar(MAX) NOT NULL,
    [Notes] nvarchar(MAX) NULL,
    [SentByUserId] int NULL,
    [SentAt] datetime2 NULL,
    [FollowUpAt] datetime2 NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Quotations] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'RawLeadPayloads')
BEGIN
CREATE TABLE [RawLeadPayloads] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [Source] int NOT NULL,
    [SourceDetail] nvarchar(MAX) NULL,
    [Payload] nvarchar(MAX) NOT NULL,
    [ReceivedAt] datetime2 NOT NULL,
    [ProcessingStatus] nvarchar(50) NOT NULL,
    [ProcessedAt] datetime2 NULL,
    [ErrorMessage] nvarchar(MAX) NULL,
    [ExternalId] nvarchar(500) NULL,
    [ResultLeadId] int NULL,
    CONSTRAINT [PK_RawLeadPayloads] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'SalesOrders')
BEGIN
CREATE TABLE [SalesOrders] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [ContractId] int NOT NULL,
    [Number] nvarchar(450) NOT NULL,
    [OrderDate] datetime2 NOT NULL,
    [DeliveryDate] datetime2 NULL,
    [Volume] decimal(18,2) NOT NULL,
    [DeliveryAddress] nvarchar(MAX) NULL,
    [DeliveryLatitude] float NULL,
    [DeliveryLongitude] float NULL,
    [Status] nvarchar(MAX) NOT NULL,
    [Notes] nvarchar(MAX) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_SalesOrders] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Schema')
BEGIN
CREATE TABLE [Schema] (
    [Version] int NOT NULL,
    CONSTRAINT [PK_Schema] PRIMARY KEY CLUSTERED ([Version])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Server')
BEGIN
CREATE TABLE [Server] (
    [Id] nvarchar(200) NOT NULL,
    [Data] nvarchar(MAX) NULL,
    [LastHeartbeat] datetime NOT NULL,
    CONSTRAINT [PK_Server] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Set')
BEGIN
CREATE TABLE [Set] (
    [Key] nvarchar(100) NOT NULL,
    [Score] float NOT NULL,
    [Value] nvarchar(256) NOT NULL,
    [ExpireAt] datetime NULL,
    CONSTRAINT [PK_Set] PRIMARY KEY CLUSTERED ([Key], [Value])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'State')
BEGIN
CREATE TABLE [State] (
    [Id] bigint IDENTITY(1,1) NOT NULL,
    [JobId] bigint NOT NULL,
    [Name] nvarchar(20) NOT NULL,
    [Reason] nvarchar(100) NULL,
    [CreatedAt] datetime NOT NULL,
    [Data] nvarchar(MAX) NULL,
    CONSTRAINT [PK_State] PRIMARY KEY CLUSTERED ([JobId], [Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'WhatsAppInquiryTickets')
BEGIN
CREATE TABLE [WhatsAppInquiryTickets] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [WhatsAppContactId] int NOT NULL,
    [CustomerPhone] nvarchar(50) NOT NULL,
    [CustomerName] nvarchar(200) NULL,
    [Department] nvarchar(50) NOT NULL DEFAULT ('GeneralInquiry'),
    [Status] nvarchar(50) NOT NULL DEFAULT ('OpenQueue'),
    [AssignedAgentId] int NULL,
    [AssignedAgentName] nvarchar(100) NULL,
    [LastInquiryMessage] nvarchar(MAX) NULL,
    [LastInquiryAt] datetime2 NOT NULL DEFAULT (sysutcdatetime()),
    [ClaimedAt] datetime2 NULL,
    [ResolvedAt] datetime2 NULL,
    [CreatedAt] datetime2 NOT NULL DEFAULT (sysutcdatetime()),
    [TicketNumber] nvarchar(50) NULL,
    CONSTRAINT [PK_WhatsAppInquiryTickets] PRIMARY KEY CLUSTERED ([Id])
);
END
GO



-- =====================================================================
-- GREEN CONCRETE KHADRA WHATSAPP & SUPPORT DATABASE SCHEMA (WhatsAppDb)
-- Zero-Data Setup Script with Default Administrator Seed
-- =====================================================================

IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'WhatsAppDb')
BEGIN
    CREATE DATABASE [WhatsAppDb];
END
GO

USE [WhatsAppDb];
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Contacts')
BEGIN
CREATE TABLE [Contacts] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [PhoneNumber] nvarchar(20) NOT NULL,
    [Name] nvarchar(100) NULL,
    [WhatsAppId] nvarchar(50) NULL,
    [FirstContactAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [LastContactAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [IsActive] bit NOT NULL DEFAULT ((1)),
    CONSTRAINT [PK_Contacts] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'DashboardUsers')
BEGIN
CREATE TABLE [DashboardUsers] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [Username] nvarchar(50) NOT NULL,
    [FullName] nvarchar(100) NOT NULL,
    [Email] nvarchar(100) NULL,
    [PasswordHash] nvarchar(256) NOT NULL,
    [Role] nvarchar(50) NOT NULL DEFAULT ('Admin'),
    [AllowedPages] nvarchar(500) NOT NULL DEFAULT ('[""dashboard"",""queries"",""users""]'),
    [IsActive] bit NOT NULL DEFAULT ((1)),
    [CreatedAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [LastLoginAt] datetime2 NULL,
    [Department] nvarchar(50) NULL DEFAULT ('All'),
    [CanBypass24hWindow] bit NOT NULL DEFAULT ((0)),
    CONSTRAINT [PK_DashboardUsers] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Messages')
BEGIN
CREATE TABLE [Messages] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [WhatsAppMessageId] nvarchar(100) NULL,
    [ContactId] int NOT NULL,
    [FromNumber] nvarchar(20) NOT NULL,
    [ToNumber] nvarchar(20) NOT NULL,
    [Body] nvarchar(MAX) NOT NULL,
    [MessageType] nvarchar(20) NOT NULL DEFAULT ('text'),
    [Direction] nvarchar(20) NOT NULL DEFAULT ('incoming'),
    [Status] nvarchar(20) NOT NULL DEFAULT ('received'),
    [ReceivedAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [SentAt] datetime2 NULL,
    [RawPayload] nvarchar(MAX) NULL,
    CONSTRAINT [PK_Messages] PRIMARY KEY CLUSTERED ([Id])
);
END
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Tickets')
BEGIN
CREATE TABLE [Tickets] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [TicketNumber] nvarchar(50) NOT NULL,
    [PhoneNumber] nvarchar(20) NOT NULL,
    [CustomerName] nvarchar(100) NULL,
    [Category] nvarchar(50) NULL,
    [Department] nvarchar(50) NULL,
    [Status] nvarchar(50) NOT NULL DEFAULT ('Open'),
    [Summary] nvarchar(500) NULL,
    [DetailsJson] nvarchar(MAX) NULL DEFAULT ('{}'),
    [CreatedAt] datetime2 NOT NULL DEFAULT (getutcdate()),
    [ResolvedAt] datetime2 NULL,
    CONSTRAINT [PK_Tickets] PRIMARY KEY CLUSTERED ([Id])
);
END
GO


-- Default Administrator Seed (Password: Admin@123, SHA256 hashed)
IF NOT EXISTS (SELECT 1 FROM DashboardUsers WHERE Username = 'admin')
BEGIN
    INSERT INTO DashboardUsers (Username, PasswordHash, FullName, Email, Role, Department, IsActive, CreatedAt, CanBypass24hWindow)
    VALUES ('admin', 'e86f78a8a3caf0b60d8e74e5942aa6d86dc150cd3c03338aef25b7d2d7e3acc7', 'System Administrator', 'admin@greenconcrete.sa', 'Admin', 'Management', 1, GETDATE(), 1);
END
GO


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

