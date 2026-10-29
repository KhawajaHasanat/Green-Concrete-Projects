-- ============================================================
-- WhatsApp Webhook Database Setup Script
-- Database: SQL Server LocalDB
-- Run this in: SQL Server Management Studio (SSMS)
--              or Visual Studio → View → SQL Server Object Explorer
-- ============================================================

-- ── Step 1: Create Database (if not exists) ──────────────────
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'WhatsAppDb')
BEGIN
    CREATE DATABASE WhatsAppDb;
    PRINT '✅ Database WhatsAppDb created.';
END
ELSE
BEGIN
    PRINT '⚠️  Database WhatsAppDb already exists. Skipping creation.';
END
GO

USE WhatsAppDb;
GO

-- ── Step 2: Create Contacts Table ────────────────────────────
IF NOT EXISTS (
    SELECT * FROM INFORMATION_SCHEMA.TABLES
    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'Contacts'
)
BEGIN
    CREATE TABLE dbo.Contacts (
        Id             INT IDENTITY(1,1)   NOT NULL,
        PhoneNumber    NVARCHAR(20)        NOT NULL,
        Name           NVARCHAR(100)       NULL,
        WhatsAppId     NVARCHAR(50)        NULL,
        FirstContactAt DATETIME2           NOT NULL CONSTRAINT DF_Contacts_FirstContactAt DEFAULT (GETUTCDATE()),
        LastContactAt  DATETIME2           NOT NULL CONSTRAINT DF_Contacts_LastContactAt  DEFAULT (GETUTCDATE()),
        IsActive       BIT                 NOT NULL CONSTRAINT DF_Contacts_IsActive        DEFAULT (1),

        CONSTRAINT PK_Contacts PRIMARY KEY CLUSTERED (Id ASC),
        CONSTRAINT UQ_Contacts_PhoneNumber UNIQUE (PhoneNumber)
    );

    CREATE NONCLUSTERED INDEX IX_Contacts_WhatsAppId
        ON dbo.Contacts (WhatsAppId ASC);

    PRINT '✅ Table Contacts created.';
END
ELSE
BEGIN
    PRINT '⚠️  Table Contacts already exists. Skipping.';
END
GO

-- ── Step 3: Create Messages Table ────────────────────────────
IF NOT EXISTS (
    SELECT * FROM INFORMATION_SCHEMA.TABLES
    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'Messages'
)
BEGIN
    CREATE TABLE dbo.Messages (
        Id                 INT IDENTITY(1,1)   NOT NULL,
        WhatsAppMessageId  NVARCHAR(100)       NULL,
        ContactId          INT                 NOT NULL,
        FromNumber         NVARCHAR(20)        NOT NULL,
        ToNumber           NVARCHAR(20)        NOT NULL,
        Body               NVARCHAR(MAX)       NOT NULL,
        MessageType        NVARCHAR(20)        NOT NULL CONSTRAINT DF_Messages_MessageType DEFAULT ('text'),
        Direction          NVARCHAR(20)        NOT NULL CONSTRAINT DF_Messages_Direction   DEFAULT ('incoming'),
        Status             NVARCHAR(20)        NOT NULL CONSTRAINT DF_Messages_Status      DEFAULT ('received'),
        ReceivedAt         DATETIME2           NOT NULL CONSTRAINT DF_Messages_ReceivedAt  DEFAULT (GETUTCDATE()),
        SentAt             DATETIME2           NULL,
        RawPayload         NVARCHAR(MAX)       NULL,

        CONSTRAINT PK_Messages PRIMARY KEY CLUSTERED (Id ASC),

        CONSTRAINT FK_Messages_Contacts
            FOREIGN KEY (ContactId)
            REFERENCES dbo.Contacts (Id)
            ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_Messages_WhatsAppMessageId
        ON dbo.Messages (WhatsAppMessageId ASC);

    CREATE NONCLUSTERED INDEX IX_Messages_ReceivedAt
        ON dbo.Messages (ReceivedAt DESC);

    CREATE NONCLUSTERED INDEX IX_Messages_ContactId
        ON dbo.Messages (ContactId ASC);

    PRINT '✅ Table Messages created.';
END
ELSE
BEGIN
    PRINT '⚠️  Table Messages already exists. Skipping.';
END
GO

-- ── Step 4: Create Tickets Table ─────────────────────────────
IF NOT EXISTS (
    SELECT * FROM INFORMATION_SCHEMA.TABLES
    WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'Tickets'
)
BEGIN
    CREATE TABLE dbo.Tickets (
        Id             INT IDENTITY(1,1)   NOT NULL,
        TicketNumber   NVARCHAR(50)        NOT NULL,
        PhoneNumber    NVARCHAR(20)        NOT NULL,
        CustomerName   NVARCHAR(100)       NULL,
        Category       NVARCHAR(50)        NULL,
        Department     NVARCHAR(50)        NULL,
        Status         NVARCHAR(50)        NOT NULL CONSTRAINT DF_Tickets_Status DEFAULT ('Open'),
        Summary        NVARCHAR(500)       NULL,
        DetailsJson    NVARCHAR(MAX)       NULL CONSTRAINT DF_Tickets_DetailsJson DEFAULT ('{}'),
        CreatedAt      DATETIME2           NOT NULL CONSTRAINT DF_Tickets_CreatedAt DEFAULT (GETUTCDATE()),
        ResolvedAt     DATETIME2           NULL,

        CONSTRAINT PK_Tickets PRIMARY KEY CLUSTERED (Id ASC),
        CONSTRAINT UQ_Tickets_TicketNumber UNIQUE (TicketNumber)
    );

    CREATE NONCLUSTERED INDEX IX_Tickets_PhoneNumber ON dbo.Tickets (PhoneNumber ASC);
    CREATE NONCLUSTERED INDEX IX_Tickets_CreatedAt ON dbo.Tickets (CreatedAt DESC);

    PRINT '✅ Table Tickets created.';
END
ELSE
BEGIN
    PRINT '⚠️  Table Tickets already exists. Skipping.';
END
GO

-- ── Step 5: Verify Setup ──────────────────────────────────────
SELECT 
    'Contacts' AS TableName, COUNT(*) AS RowCount FROM dbo.Contacts
UNION ALL
SELECT 
    'Messages', COUNT(*) FROM dbo.Messages
UNION ALL
SELECT 
    'Tickets', COUNT(*) FROM dbo.Tickets;

PRINT '';
PRINT '✅ WhatsApp Database setup complete!';
PRINT '   Database : WhatsAppDb';
PRINT '   Tables   : Contacts, Messages, Tickets';
PRINT '   Ready for .NET API connection.';
GO
