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
