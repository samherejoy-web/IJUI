-- ============================================================
-- InfoJoy Database Bootstrap Script
-- Run this once on any new SQL Server to create all tables,
-- indexes, and seed data required for InfoJoy to start.
--
-- Compatible with: SQL Server 2019+ / Azure SQL
-- Target DB: InfoJoyDB  (adjust USE statement if different)
--
-- Usage:
--   sqlcmd -S <server> -U <user> -P <password> -i schema.sql
--   Or run in SSMS / Azure Data Studio
-- ============================================================

SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- ── 1. Create database if it does not exist ──────────────────
IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name = 'InfoJoyDB')
BEGIN
    CREATE DATABASE InfoJoyDB
        COLLATE SQL_Latin1_General_CP1_CI_AS;
    PRINT 'Database InfoJoyDB created.';
END
ELSE
    PRINT 'Database InfoJoyDB already exists — skipping create.';
GO

USE InfoJoyDB;
GO

-- ============================================================
-- ASP.NET Core Identity tables
-- (Normally created by EF Core Identity; included here for
--  cold-start bootstrap on a brand-new server.)
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetRoles')
BEGIN
    CREATE TABLE AspNetRoles (
        Id              NVARCHAR(450) NOT NULL PRIMARY KEY,
        Name            NVARCHAR(256) NULL,
        NormalizedName  NVARCHAR(256) NULL,
        ConcurrencyStamp NVARCHAR(MAX) NULL
    );
    CREATE UNIQUE INDEX RoleNameIndex ON AspNetRoles (NormalizedName)
        WHERE NormalizedName IS NOT NULL;
    PRINT 'Created AspNetRoles';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetUsers')
BEGIN
    CREATE TABLE AspNetUsers (
        Id                          NVARCHAR(450)   NOT NULL PRIMARY KEY,
        UserName                    NVARCHAR(256)   NULL,
        NormalizedUserName          NVARCHAR(256)   NULL,
        Email                       NVARCHAR(256)   NULL,
        NormalizedEmail             NVARCHAR(256)   NULL,
        EmailConfirmed              BIT             NOT NULL DEFAULT 0,
        PasswordHash                NVARCHAR(MAX)   NULL,
        SecurityStamp               NVARCHAR(MAX)   NULL,
        ConcurrencyStamp            NVARCHAR(MAX)   NULL,
        PhoneNumber                 NVARCHAR(MAX)   NULL,
        PhoneNumberConfirmed        BIT             NOT NULL DEFAULT 0,
        TwoFactorEnabled            BIT             NOT NULL DEFAULT 0,
        LockoutEnd                  DATETIMEOFFSET  NULL,
        LockoutEnabled              BIT             NOT NULL DEFAULT 0,
        AccessFailedCount           INT             NOT NULL DEFAULT 0,
        -- InfoJoy custom columns
        FirstName                   NVARCHAR(200)   NOT NULL DEFAULT '',
        LastName                    NVARCHAR(200)   NOT NULL DEFAULT '',
        ContactNo                   NVARCHAR(50)    NOT NULL DEFAULT '',
        Title                       NVARCHAR(200)   NOT NULL DEFAULT '',
        CompanyName                 NVARCHAR(300)   NOT NULL DEFAULT '',
        City                        NVARCHAR(200)   NOT NULL DEFAULT '',
        [State]                     NVARCHAR(200)   NOT NULL DEFAULT '',
        Country                     NVARCHAR(200)   NOT NULL DEFAULT '',
        TenantId                    NVARCHAR(200)   NOT NULL DEFAULT '',
        Role                        NVARCHAR(100)   NOT NULL DEFAULT 'TenantRole',
        IsOwner                     BIT             NOT NULL DEFAULT 1,
        IsActive                    BIT             NOT NULL DEFAULT 1,
        CreatedOnUtc                DATETIME2       NOT NULL DEFAULT GETUTCDATE(),
        FailedLoginCount            INT             NOT NULL DEFAULT 0,
        LockedUntilUtc              DATETIME2       NULL,
        LastLoginUtc                DATETIME2       NULL,
        RefreshTokenHash            NVARCHAR(MAX)   NULL,
        RefreshTokenFamily          NVARCHAR(MAX)   NULL,
        RefreshTokenExpiresUtc      DATETIME2       NULL,
        TwoFactorSecret             NVARCHAR(MAX)   NULL,
        RecoveryCodesJson           NVARCHAR(MAX)   NULL,
        EmailVerificationToken      NVARCHAR(MAX)   NULL,
        EmailVerificationExpiresUtc DATETIME2       NULL,
        IsEmailVerified             BIT             NOT NULL DEFAULT 0,
        PasswordResetTokenHash      NVARCHAR(MAX)   NULL,
        PasswordResetExpiresUtc     DATETIME2       NULL,
        ProfilePhotoBase64          NVARCHAR(MAX)   NULL,
        InviteToken                 NVARCHAR(MAX)   NULL,
        InviteTokenExpiresUtc       DATETIME2       NULL
    );
    CREATE UNIQUE INDEX UserNameIndex  ON AspNetUsers (NormalizedUserName) WHERE NormalizedUserName IS NOT NULL;
    CREATE INDEX EmailIndex            ON AspNetUsers (NormalizedEmail)    WHERE NormalizedEmail    IS NOT NULL;
    CREATE INDEX IX_Users_TenantId     ON AspNetUsers (TenantId);
    PRINT 'Created AspNetUsers';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetUserRoles')
BEGIN
    CREATE TABLE AspNetUserRoles (
        UserId  NVARCHAR(450) NOT NULL,
        RoleId  NVARCHAR(450) NOT NULL,
        PRIMARY KEY (UserId, RoleId),
        FOREIGN KEY (UserId) REFERENCES AspNetUsers (Id) ON DELETE CASCADE,
        FOREIGN KEY (RoleId) REFERENCES AspNetRoles  (Id) ON DELETE CASCADE
    );
    PRINT 'Created AspNetUserRoles';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetUserClaims')
BEGIN
    CREATE TABLE AspNetUserClaims (
        Id          INT IDENTITY(1,1) PRIMARY KEY,
        UserId      NVARCHAR(450) NOT NULL,
        ClaimType   NVARCHAR(MAX) NULL,
        ClaimValue  NVARCHAR(MAX) NULL,
        FOREIGN KEY (UserId) REFERENCES AspNetUsers (Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_AspNetUserClaims_UserId ON AspNetUserClaims (UserId);
    PRINT 'Created AspNetUserClaims';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetUserLogins')
BEGIN
    CREATE TABLE AspNetUserLogins (
        LoginProvider       NVARCHAR(128) NOT NULL,
        ProviderKey         NVARCHAR(128) NOT NULL,
        ProviderDisplayName NVARCHAR(MAX) NULL,
        UserId              NVARCHAR(450) NOT NULL,
        PRIMARY KEY (LoginProvider, ProviderKey),
        FOREIGN KEY (UserId) REFERENCES AspNetUsers (Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_AspNetUserLogins_UserId ON AspNetUserLogins (UserId);
    PRINT 'Created AspNetUserLogins';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetUserTokens')
BEGIN
    CREATE TABLE AspNetUserTokens (
        UserId          NVARCHAR(450) NOT NULL,
        LoginProvider   NVARCHAR(128) NOT NULL,
        Name            NVARCHAR(128) NOT NULL,
        Value           NVARCHAR(MAX) NULL,
        PRIMARY KEY (UserId, LoginProvider, Name),
        FOREIGN KEY (UserId) REFERENCES AspNetUsers (Id) ON DELETE CASCADE
    );
    PRINT 'Created AspNetUserTokens';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AspNetRoleClaims')
BEGIN
    CREATE TABLE AspNetRoleClaims (
        Id          INT IDENTITY(1,1) PRIMARY KEY,
        RoleId      NVARCHAR(450) NOT NULL,
        ClaimType   NVARCHAR(MAX) NULL,
        ClaimValue  NVARCHAR(MAX) NULL,
        FOREIGN KEY (RoleId) REFERENCES AspNetRoles (Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_AspNetRoleClaims_RoleId ON AspNetRoleClaims (RoleId);
    PRINT 'Created AspNetRoleClaims';
END
GO

-- ============================================================
-- InfoJoy domain tables
-- ============================================================

-- ── Companies ────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Companies')
BEGIN
    CREATE TABLE Companies (
        CompanyId           UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        CompanyName         NVARCHAR(500)    NOT NULL DEFAULT '',
        CompanyURL          NVARCHAR(500)    NOT NULL DEFAULT '',
        Address             NVARCHAR(1000)   NOT NULL DEFAULT '',
        City                NVARCHAR(200)    NOT NULL DEFAULT '',
        [State]             NVARCHAR(200)    NOT NULL DEFAULT '',
        Country             NVARCHAR(200)    NOT NULL DEFAULT '',
        ZipCode             NVARCHAR(50)     NOT NULL DEFAULT '',
        Phone               NVARCHAR(100)    NOT NULL DEFAULT '',
        Fax                 NVARCHAR(100)    NOT NULL DEFAULT '',
        EmployeeSize        NVARCHAR(100)    NOT NULL DEFAULT '',
        Revenue             NVARCHAR(100)    NOT NULL DEFAULT '',
        IndustryType        NVARCHAR(300)    NOT NULL DEFAULT '',
        SubIndustry         NVARCHAR(300)    NOT NULL DEFAULT '',
        Technology          NVARCHAR(MAX)    NOT NULL DEFAULT '',
        About               NVARCHAR(MAX)    NOT NULL DEFAULT '',
        CompanyLinkedin     NVARCHAR(500)    NOT NULL DEFAULT '',
        CompanyFacebook     NVARCHAR(500)    NOT NULL DEFAULT '',
        CompanyTwitter      NVARCHAR(500)    NOT NULL DEFAULT '',
        SIC_code            NVARCHAR(100)    NOT NULL DEFAULT '',
        RegionCode          NVARCHAR(100)    NOT NULL DEFAULT '',
        IsActive            BIT              NOT NULL DEFAULT 1,
        CreatedOnUtc        DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    -- Performance indexes for 500M+ record scale
    CREATE INDEX IX_Companies_Country    ON Companies (Country)     INCLUDE (CompanyName, CompanyURL);
    CREATE INDEX IX_Companies_Industry   ON Companies (IndustryType);
    CREATE INDEX IX_Companies_Name       ON Companies (CompanyName);
    CREATE INDEX IX_Companies_URL        ON Companies (CompanyURL);
    CREATE INDEX IX_Companies_IsActive   ON Companies (IsActive)    INCLUDE (CompanyId, CompanyName);
    PRINT 'Created Companies';
END
GO

-- ── Contacts ─────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Contacts')
BEGIN
    CREATE TABLE Contacts (
        LeadProfileId   UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        CompanyId       UNIQUEIDENTIFIER NOT NULL,
        FirstName       NVARCHAR(200)    NOT NULL DEFAULT '',
        LastName        NVARCHAR(200)    NOT NULL DEFAULT '',
        Email           NVARCHAR(500)    NOT NULL DEFAULT '',
        Title           NVARCHAR(300)    NOT NULL DEFAULT '',
        SeniorityLevel  NVARCHAR(100)    NOT NULL DEFAULT '',
        Department      NVARCHAR(200)    NOT NULL DEFAULT '',
        DirectPhone     NVARCHAR(100)    NOT NULL DEFAULT '',
        Extension       NVARCHAR(50)     NOT NULL DEFAULT '',
        EmployeeLinkedIn NVARCHAR(500)   NOT NULL DEFAULT '',
        EmployeeFacebook NVARCHAR(500)   NOT NULL DEFAULT '',
        EmployeeTwitter  NVARCHAR(500)   NOT NULL DEFAULT '',
        TimeZone        NVARCHAR(100)    NOT NULL DEFAULT '',
        Keywords        NVARCHAR(MAX)    NOT NULL DEFAULT '',
        IsActive        BIT              NOT NULL DEFAULT 1,
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        FOREIGN KEY (CompanyId) REFERENCES Companies (CompanyId)
    );
    -- Core search indexes — required at 500M+ scale
    CREATE INDEX IX_Contacts_CompanyId      ON Contacts (CompanyId);
    CREATE INDEX IX_Contacts_Email          ON Contacts (Email);
    CREATE INDEX IX_Contacts_Title          ON Contacts (Title)         INCLUDE (FirstName, LastName, Email);
    CREATE INDEX IX_Contacts_Seniority      ON Contacts (SeniorityLevel);
    CREATE INDEX IX_Contacts_Department     ON Contacts (Department);
    CREATE INDEX IX_Contacts_Name           ON Contacts (LastName, FirstName);
    CREATE INDEX IX_Contacts_IsActive       ON Contacts (IsActive)      INCLUDE (LeadProfileId, FirstName, LastName, Email, Title);
    PRINT 'Created Contacts';
END
GO

-- ── Tenants ──────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Tenants')
BEGIN
    CREATE TABLE Tenants (
        TenantId            NVARCHAR(200)   NOT NULL PRIMARY KEY,
        TenantName          NVARCHAR(500)   NOT NULL DEFAULT '',
        OwnerId             NVARCHAR(450)   NOT NULL DEFAULT '',
        SubscriptionName    NVARCHAR(200)   NOT NULL DEFAULT 'Professional',
        AvailableCredit     INT             NOT NULL DEFAULT 1000,
        UserLimit           INT             NOT NULL DEFAULT 5,
        ValidityStartFrom   DATETIME2       NOT NULL DEFAULT GETUTCDATE(),
        ValidityEndOn       DATETIME2       NOT NULL DEFAULT DATEADD(YEAR, 1, GETUTCDATE()),
        SubscriptionStatus  NVARCHAR(100)   NOT NULL DEFAULT 'Active',
        IsActive            BIT             NOT NULL DEFAULT 1,
        CreatedOnUtc        DATETIME2       NOT NULL DEFAULT GETUTCDATE(),
        StripeCustomerId    NVARCHAR(500)   NULL,
        PlanId              UNIQUEIDENTIFIER NULL,
        IsTrialActive       BIT             NOT NULL DEFAULT 1,
        TrialEndsOnUtc      DATETIME2       NULL
    );
    PRINT 'Created Tenants';
END
GO

-- ── Subscription Plans ───────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'SubscriptionPlans')
BEGIN
    CREATE TABLE SubscriptionPlans (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        PlanName        NVARCHAR(200)    NOT NULL DEFAULT '',
        Price           DECIMAL(18,2)    NOT NULL DEFAULT 0,
        DownloadLimit   INT              NOT NULL DEFAULT 0,
        ViewLimit       INT              NOT NULL DEFAULT 0,
        UsersLimit      INT              NOT NULL DEFAULT 1,
        FeaturesJson    NVARCHAR(MAX)    NOT NULL DEFAULT '[]',
        IsActive        BIT              NOT NULL DEFAULT 1,
        StripePriceId   NVARCHAR(300)    NOT NULL DEFAULT '',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    PRINT 'Created SubscriptionPlans';
END
GO

-- ── Tenant Subscriptions ─────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'TenantSubscriptions')
BEGIN
    CREATE TABLE TenantSubscriptions (
        Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        TenantId                NVARCHAR(200)    NOT NULL,
        PlanId                  UNIQUEIDENTIFIER NOT NULL,
        StripeCustomerId        NVARCHAR(500)    NOT NULL DEFAULT '',
        StripeSubscriptionId    NVARCHAR(500)    NOT NULL DEFAULT '',
        [Status]                NVARCHAR(100)    NOT NULL DEFAULT 'Active',
        ValidFrom               DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        ValidTo                 DATETIME2        NOT NULL DEFAULT DATEADD(YEAR, 1, GETUTCDATE()),
        CreatedOnUtc            DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        FOREIGN KEY (PlanId) REFERENCES SubscriptionPlans (Id)
    );
    CREATE INDEX IX_TenantSubs_TenantId ON TenantSubscriptions (TenantId);
    PRINT 'Created TenantSubscriptions';
END
GO

-- ── Payment History ──────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PaymentHistories')
BEGIN
    CREATE TABLE PaymentHistories (
        Id                      UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        TenantId                NVARCHAR(200)    NOT NULL,
        Amount                  DECIMAL(18,2)    NOT NULL DEFAULT 0,
        Currency                NVARCHAR(10)     NOT NULL DEFAULT 'usd',
        StripePaymentIntentId   NVARCHAR(500)    NOT NULL DEFAULT '',
        [Status]                NVARCHAR(100)    NOT NULL DEFAULT 'Succeeded',
        Description             NVARCHAR(1000)   NOT NULL DEFAULT '',
        CreatedOnUtc            DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_PaymentHistories_TenantId ON PaymentHistories (TenantId);
    PRINT 'Created PaymentHistories';
END
GO

-- ── Downloads (Export Jobs) ───────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Downloads')
BEGIN
    CREATE TABLE Downloads (
        MyDownloadsId   UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        DownloadName    NVARCHAR(500)    NOT NULL DEFAULT '',
        DownloadCount   INT              NOT NULL DEFAULT 0,
        AzureStorageLink NVARCHAR(MAX)  NOT NULL DEFAULT '',
        CreatedBy       NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        DownloadType    NVARCHAR(100)    NOT NULL DEFAULT 'Contact',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        ExportStatus    NVARCHAR(50)     NOT NULL DEFAULT 'Ready',
        FilePath        NVARCHAR(MAX)    NULL,
        ExpiresOnUtc    DATETIME2        NULL,
        FilterParamsJson NVARCHAR(MAX)   NULL,
        TotalRecords    INT              NOT NULL DEFAULT 0
    );
    CREATE INDEX IX_Downloads_TenantId     ON Downloads (TenantId);
    CREATE INDEX IX_Downloads_CreatedBy    ON Downloads (CreatedBy);
    CREATE INDEX IX_Downloads_ExportStatus ON Downloads (ExportStatus) INCLUDE (TenantId);
    CREATE INDEX IX_Downloads_CreatedOnUtc ON Downloads (CreatedOnUtc);
    PRINT 'Created Downloads';
END
GO

-- ── Contact Reveals ───────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ContactReveals')
BEGIN
    CREATE TABLE ContactReveals (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        UserId          NVARCHAR(450)    NOT NULL DEFAULT '',
        LeadProfileId   UNIQUEIDENTIFIER NOT NULL,
        EmailRevealed   BIT              NOT NULL DEFAULT 0,
        PhoneRevealed   BIT              NOT NULL DEFAULT 0,
        CreditsUsed     INT              NOT NULL DEFAULT 0,
        RevealedOnUtc   DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_ContactReveals_TenantLead ON ContactReveals (TenantId, LeadProfileId);
    CREATE INDEX IX_ContactReveals_UserId      ON ContactReveals (UserId);
    CREATE INDEX IX_ContactReveals_RevealedOn  ON ContactReveals (RevealedOnUtc);
    PRINT 'Created ContactReveals';
END
GO

-- ── User Lists ────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'UserLists')
BEGIN
    CREATE TABLE UserLists (
        ListId          UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        ListName        NVARCHAR(500)    NOT NULL DEFAULT '',
        CreatedBy       NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        IsLeadList      BIT              NOT NULL DEFAULT 1,
        RecordCount     INT              NOT NULL DEFAULT 0,
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_UserLists_TenantId  ON UserLists (TenantId);
    CREATE INDEX IX_UserLists_CreatedBy ON UserLists (CreatedBy);
    PRINT 'Created UserLists';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'UserListItems')
BEGIN
    CREATE TABLE UserListItems (
        ItemId          UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        ListId          UNIQUEIDENTIFIER NOT NULL,
        LeadProfileId   UNIQUEIDENTIFIER NOT NULL,
        AddedOnUtc      DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        FOREIGN KEY (ListId) REFERENCES UserLists (ListId) ON DELETE CASCADE
    );
    CREATE INDEX IX_UserListItems_ListId       ON UserListItems (ListId);
    CREATE INDEX IX_UserListItems_LeadProfile  ON UserListItems (LeadProfileId);
    PRINT 'Created UserListItems';
END
GO

-- ── Saved Searches ────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'SavedSearches')
BEGIN
    CREATE TABLE SavedSearches (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        Name            NVARCHAR(500)    NOT NULL DEFAULT '',
        SearchType      NVARCHAR(100)    NOT NULL DEFAULT 'Contact',
        ParamsJson      NVARCHAR(MAX)    NOT NULL DEFAULT '{}',
        UserId          NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        UpdatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_SavedSearches_TenantId ON SavedSearches (TenantId);
    CREATE INDEX IX_SavedSearches_UserId   ON SavedSearches (UserId);
    PRINT 'Created SavedSearches';
END
GO

-- ── Suppression Lists ─────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'SuppressionLists')
BEGIN
    CREATE TABLE SuppressionLists (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        ListName        NVARCHAR(500)    NOT NULL DEFAULT '',
        ListType        NVARCHAR(100)    NOT NULL DEFAULT 'Email',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        CreatedBy       NVARCHAR(450)    NOT NULL DEFAULT '',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_SuppressionLists_TenantId ON SuppressionLists (TenantId);
    PRINT 'Created SuppressionLists';
END
GO

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'SuppressionRecords')
BEGIN
    CREATE TABLE SuppressionRecords (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        ListId          UNIQUEIDENTIFIER NOT NULL,
        Value           NVARCHAR(500)    NOT NULL DEFAULT '',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
        FOREIGN KEY (ListId) REFERENCES SuppressionLists (Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_SuppressionRecords_ListId ON SuppressionRecords (ListId);
    CREATE INDEX IX_SuppressionRecords_Value  ON SuppressionRecords (Value);
    PRINT 'Created SuppressionRecords';
END
GO

-- ── Notifications ─────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Notifications')
BEGIN
    CREATE TABLE Notifications (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        Title           NVARCHAR(500)    NOT NULL DEFAULT '',
        Message         NVARCHAR(MAX)    NOT NULL DEFAULT '',
        [Type]          NVARCHAR(100)    NOT NULL DEFAULT 'Info',
        IsRead          BIT              NOT NULL DEFAULT 0,
        ActionUrl       NVARCHAR(1000)   NULL,
        UserId          NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_Notifications_UserId  ON Notifications (UserId)   INCLUDE (IsRead, CreatedOnUtc);
    CREATE INDEX IX_Notifications_Unread  ON Notifications (UserId, IsRead) WHERE IsRead = 0;
    PRINT 'Created Notifications';
END
GO

-- ── Activities ────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Activities')
BEGIN
    CREATE TABLE Activities (
        Id              UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        Description     NVARCHAR(MAX)    NOT NULL DEFAULT '',
        EntityId        NVARCHAR(450)    NOT NULL DEFAULT '',
        EntityType      NVARCHAR(100)    NOT NULL DEFAULT '',
        UserId          NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_Activities_TenantId     ON Activities (TenantId);
    CREATE INDEX IX_Activities_UserId       ON Activities (UserId);
    CREATE INDEX IX_Activities_CreatedOnUtc ON Activities (CreatedOnUtc);
    PRINT 'Created Activities';
END
GO

-- ── Bulk Upload Staging ───────────────────────────────────────
-- All user uploads land here; Admin reviews before promotion to
-- Companies / Contacts main tables.
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'UploadStaging')
BEGIN
    CREATE TABLE UploadStaging (
        StagingId       UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        FileName        NVARCHAR(500)    NOT NULL DEFAULT '',
        EntityType      NVARCHAR(100)    NOT NULL DEFAULT 'Contact',  -- Contact | Company
        RowJson         NVARCHAR(MAX)    NOT NULL DEFAULT '{}',        -- raw row as JSON
        MappingJson     NVARCHAR(MAX)    NOT NULL DEFAULT '{}',        -- column→field mapping
        UploadedBy      NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        [Status]        NVARCHAR(50)     NOT NULL DEFAULT 'Pending',   -- Pending | Approved | Rejected
        ReviewedBy      NVARCHAR(450)    NULL,
        ReviewedOnUtc   DATETIME2        NULL,
        ReviewNote      NVARCHAR(1000)   NULL,
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_UploadStaging_Status    ON UploadStaging ([Status]) INCLUDE (TenantId, EntityType);
    CREATE INDEX IX_UploadStaging_TenantId  ON UploadStaging (TenantId);
    CREATE INDEX IX_UploadStaging_UploadedBy ON UploadStaging (UploadedBy);
    PRINT 'Created UploadStaging';
END
GO

-- ── Upload Batches ────────────────────────────────────────────
-- Groups individual UploadStaging rows under one "batch" so the
-- admin can approve/reject an entire upload at once.
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'UploadBatches')
BEGIN
    CREATE TABLE UploadBatches (
        BatchId         UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        FileName        NVARCHAR(500)    NOT NULL DEFAULT '',
        EntityType      NVARCHAR(100)    NOT NULL DEFAULT 'Contact',
        TotalRows       INT              NOT NULL DEFAULT 0,
        InsertedRows    INT              NOT NULL DEFAULT 0,
        UpdatedRows     INT              NOT NULL DEFAULT 0,
        SkippedRows     INT              NOT NULL DEFAULT 0,
        ErrorRows       INT              NOT NULL DEFAULT 0,
        UploadedBy      NVARCHAR(450)    NOT NULL DEFAULT '',
        TenantId        NVARCHAR(200)    NOT NULL DEFAULT '',
        [Status]        NVARCHAR(50)     NOT NULL DEFAULT 'Pending',
        ReviewedBy      NVARCHAR(450)    NULL,
        ReviewedOnUtc   DATETIME2        NULL,
        ReviewNote      NVARCHAR(1000)   NULL,
        CreatedOnUtc    DATETIME2        NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX IX_UploadBatches_Status   ON UploadBatches ([Status]);
    CREATE INDEX IX_UploadBatches_TenantId ON UploadBatches (TenantId);
    PRINT 'Created UploadBatches';
END
GO

-- Add BatchId FK to UploadStaging (added after both tables exist)
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'UploadStaging' AND COLUMN_NAME = 'BatchId'
)
BEGIN
    ALTER TABLE UploadStaging ADD BatchId UNIQUEIDENTIFIER NULL;
    PRINT 'Added BatchId column to UploadStaging';
END
GO

-- ============================================================
-- Seed data — default roles and plans
-- ============================================================

-- Default ASP.NET Identity roles
IF NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE NormalizedName = 'SUPERADMIN')
BEGIN
    INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
    VALUES
        (NEWID(), 'SuperAdmin',  'SUPERADMIN',  NEWID()),
        (NEWID(), 'TenantRole',  'TENANTROLE',  NEWID()),
        (NEWID(), 'SubUser',     'SUBUSER',      NEWID());
    PRINT 'Seeded default roles';
END
GO

-- Default subscription plans
IF NOT EXISTS (SELECT 1 FROM SubscriptionPlans WHERE PlanName = 'Free')
BEGIN
    INSERT INTO SubscriptionPlans (Id, PlanName, Price, DownloadLimit, ViewLimit, UsersLimit, FeaturesJson, IsActive, StripePriceId)
    VALUES
        (NEWID(), 'Free',         0,    100,    500,  1,  '["100 downloads/mo","5 lists","Basic search"]',                            1, ''),
        (NEWID(), 'Professional', 99,   5000,   25000, 10, '["5000 downloads/mo","50 lists","AI search","Suppression","Priority support"]', 1, ''),
        (NEWID(), 'Enterprise',   0,   -1,     -1,   -1, '["Unlimited downloads","Unlimited lists","Buying Committee AI","Dedicated CSM"]', 1, '');
    PRINT 'Seeded default subscription plans';
END
GO

-- ============================================================
-- Production performance: partition function / scheme
-- (SQL Server Enterprise or Developer edition only)
-- Uncomment and customize for 500M+ record deployments.
-- ============================================================
--
-- CREATE PARTITION FUNCTION pfContactDate (DATETIME2)
--     AS RANGE RIGHT FOR VALUES ('2020-01-01','2021-01-01','2022-01-01','2023-01-01','2024-01-01','2025-01-01');
-- GO
-- CREATE PARTITION SCHEME psContactDate
--     AS PARTITION pfContactDate ALL TO ([PRIMARY]);
-- GO
-- -- Then recreate Contacts with ON psContactDate(CreatedOnUtc)

-- ============================================================
-- Verify all tables exist
-- ============================================================
SELECT
    TABLE_NAME,
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS c WHERE c.TABLE_NAME = t.TABLE_NAME) AS ColumnCount
FROM INFORMATION_SCHEMA.TABLES t
WHERE TABLE_TYPE = 'BASE TABLE'
ORDER BY TABLE_NAME;
GO

PRINT '=== InfoJoy schema bootstrap complete ===';
GO
