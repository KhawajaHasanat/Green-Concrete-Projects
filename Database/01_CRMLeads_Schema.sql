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

