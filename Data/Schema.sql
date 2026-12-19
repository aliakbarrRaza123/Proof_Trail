IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AspNetUsers (
        Id nvarchar(128) NOT NULL PRIMARY KEY,
        UserName nvarchar(256) NULL,
        NormalizedUserName nvarchar(256) NULL,
        Email nvarchar(256) NULL,
        NormalizedEmail nvarchar(256) NULL,
        EmailConfirmed bit NOT NULL,
        PasswordHash nvarchar(max) NULL,
        SecurityStamp nvarchar(max) NULL,
        ConcurrencyStamp nvarchar(max) NULL,
        PhoneNumber nvarchar(max) NULL,
        PhoneNumberConfirmed bit NOT NULL,
        TwoFactorEnabled bit NOT NULL,
        LockoutEnd datetimeoffset NULL,
        LockoutEnabled bit NOT NULL,
        AccessFailedCount int NOT NULL,
        FullName nvarchar(120) NOT NULL,
        CreatedAt datetime2 NOT NULL
    );
    CREATE UNIQUE INDEX UserNameIndex ON dbo.AspNetUsers(NormalizedUserName) WHERE NormalizedUserName IS NOT NULL;
    CREATE UNIQUE INDEX EmailIndex ON dbo.AspNetUsers(NormalizedEmail) WHERE NormalizedEmail IS NOT NULL;
END;
IF OBJECT_ID(N'dbo.AspNetRoles', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AspNetRoles (
        Id nvarchar(128) NOT NULL PRIMARY KEY,
        Name nvarchar(256) NULL,
        NormalizedName nvarchar(256) NULL,
        ConcurrencyStamp nvarchar(max) NULL
    );
    CREATE UNIQUE INDEX RoleNameIndex ON dbo.AspNetRoles(NormalizedName) WHERE NormalizedName IS NOT NULL;
END;
IF OBJECT_ID(N'dbo.AspNetUserRoles', N'U') IS NULL
    CREATE TABLE dbo.AspNetUserRoles (
        UserId nvarchar(128) NOT NULL REFERENCES dbo.AspNetUsers(Id),
        RoleId nvarchar(128) NOT NULL REFERENCES dbo.AspNetRoles(Id),
        PRIMARY KEY (UserId, RoleId)
    );
IF OBJECT_ID(N'dbo.Institutions', N'U') IS NULL
    CREATE TABLE dbo.Institutions (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Name nvarchar(120) NOT NULL,
        RegistrationNumber nvarchar(80) NOT NULL UNIQUE,
        UserId nvarchar(128) NOT NULL UNIQUE REFERENCES dbo.AspNetUsers(Id),
        Status int NOT NULL CONSTRAINT CK_Institution_Status CHECK (Status IN (0,1,2)),
        AppliedAt datetime2 NOT NULL
    );

-- Existing credential tables/data from older versions are deliberately left untouched.

IF COL_LENGTH(N'dbo.AspNetUsers', N'RollNumber') IS NULL
    ALTER TABLE dbo.AspNetUsers ADD RollNumber nvarchar(40) NULL;

IF COL_LENGTH(N'dbo.Institutions', N'OfficialWebsite') IS NULL
    ALTER TABLE dbo.Institutions ADD OfficialWebsite nvarchar(256) NULL;

IF OBJECT_ID(N'dbo.IssuedCredentials', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.IssuedCredentials (
        Id uniqueidentifier NOT NULL PRIMARY KEY,
        InstitutionId int NOT NULL REFERENCES dbo.Institutions(Id),
        HolderUserId nvarchar(128) NOT NULL REFERENCES dbo.AspNetUsers(Id),
        Title nvarchar(160) NOT NULL,
        IssuedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_IssuedCredentials_HolderUserId ON dbo.IssuedCredentials(HolderUserId, IssuedAt);
    CREATE INDEX IX_IssuedCredentials_InstitutionId ON dbo.IssuedCredentials(InstitutionId, IssuedAt);
END;

-- Milestone: durable notifications. Safe to run repeatedly on existing databases.
IF OBJECT_ID(N'dbo.Notifications', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Notifications (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserId nvarchar(128) NOT NULL REFERENCES dbo.AspNetUsers(Id),
        Title nvarchar(160) NOT NULL,
        Message nvarchar(500) NOT NULL,
        TargetPath nvarchar(300) NOT NULL,
        IsRead bit NOT NULL DEFAULT 0,
        CreatedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_Notifications_User_Unread_Created
        ON dbo.Notifications(UserId, IsRead, CreatedAt DESC, Id DESC);
END;

-- Signed credential upgrade. Dynamic batches avoid SQL Server new-column compilation errors.
IF COL_LENGTH(N'dbo.IssuedCredentials', N'PublicToken') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [PublicToken] varchar(64) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'DisplayId') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [DisplayId] varchar(23) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'CredentialType') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [CredentialType] nvarchar(20) NOT NULL CONSTRAINT DF_Credential_Type DEFAULT ''Certificate''');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'Program') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [Program] nvarchar(160) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'Grade') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [Grade] nvarchar(40) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'IssueDate') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [IssueDate] date NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'Status') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [Status] int NOT NULL CONSTRAINT DF_Credential_Status DEFAULT 0');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'RevokedAt') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [RevokedAt] datetime2 NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'RevokedReason') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [RevokedReason] nvarchar(300) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'RevokedByUserId') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [RevokedByUserId] nvarchar(128) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'PayloadHash') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [PayloadHash] char(64) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'Signature') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [Signature] varbinary(512) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'SigningKeyId') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [SigningKeyId] uniqueidentifier NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'PayloadVersion') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [PayloadVersion] int NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'HolderNameSnapshot') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [HolderNameSnapshot] nvarchar(120) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'RegistrationSnapshot') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [RegistrationSnapshot] nvarchar(80) NULL');
IF COL_LENGTH(N'dbo.IssuedCredentials', N'InstitutionNameSnapshot') IS NULL EXEC(N'ALTER TABLE dbo.IssuedCredentials ADD [InstitutionNameSnapshot] nvarchar(120) NULL');

IF COL_LENGTH(N'dbo.IssuedCredentials', N'DisplayId') IS NOT NULL
    EXEC(N';WITH LegacyDisplayIds AS
    (
        SELECT Id, ROW_NUMBER() OVER (ORDER BY IssuedAt, Id) AS RowNumber
        FROM dbo.IssuedCredentials
        WHERE DisplayId IS NULL
    )
    UPDATE c
    SET DisplayId = CONCAT(''PT-L'', RIGHT(REPLICATE(''0'',16) + CONVERT(varchar(20),legacy.RowNumber),16))
    FROM dbo.IssuedCredentials c
    JOIN LegacyDisplayIds legacy ON legacy.Id = c.Id;');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_Credentials_PublicToken' AND object_id=OBJECT_ID('dbo.IssuedCredentials'))
 EXEC(N'CREATE UNIQUE INDEX UX_Credentials_PublicToken ON dbo.IssuedCredentials(PublicToken) WHERE PublicToken IS NOT NULL');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_Credentials_DisplayId' AND object_id=OBJECT_ID('dbo.IssuedCredentials'))
 EXEC(N'CREATE UNIQUE INDEX UX_Credentials_DisplayId ON dbo.IssuedCredentials(DisplayId) WHERE DisplayId IS NOT NULL');
IF OBJECT_ID('dbo.InstitutionKeys','U') IS NULL
BEGIN
 CREATE TABLE dbo.InstitutionKeys(Id int IDENTITY PRIMARY KEY, InstitutionId int NOT NULL REFERENCES dbo.Institutions(Id),
 KeyId uniqueidentifier NOT NULL UNIQUE, PublicKeyPem nvarchar(max) NOT NULL,
 CreatedAt datetime2 NOT NULL, IsActive bit NOT NULL);
 CREATE UNIQUE INDEX UX_ActiveInstitutionKey ON dbo.InstitutionKeys(InstitutionId) WHERE IsActive=1;
END;
IF OBJECT_ID('dbo.LedgerEntries','U') IS NULL
BEGIN
 CREATE TABLE dbo.LedgerEntries(Sequence bigint NOT NULL PRIMARY KEY, CredentialId uniqueidentifier NOT NULL REFERENCES dbo.IssuedCredentials(Id),
 EventType varchar(10) NOT NULL CHECK(EventType IN ('Issued','Revoked')), PayloadHash char(64) NOT NULL,
 PreviousHash char(64) NOT NULL, EntryHash char(64) NOT NULL, CreatedAt datetime2(7) NOT NULL, ActorUserId nvarchar(128) NOT NULL);
 CREATE UNIQUE INDEX UX_Ledger_CredentialEvent ON dbo.LedgerEntries(CredentialId,EventType);
 CREATE UNIQUE INDEX UX_Ledger_Hash ON dbo.LedgerEntries(EntryHash);
END;
IF OBJECT_ID('dbo.LedgerAudits','U') IS NULL
 CREATE TABLE dbo.LedgerAudits(Id bigint IDENTITY PRIMARY KEY, RunAt datetime2 NOT NULL, RunByUserId nvarchar(128) NOT NULL,
 EntriesChecked bigint NOT NULL, Status varchar(10) NOT NULL, FirstBrokenSequence bigint NULL,
 FailureReason nvarchar(300) NULL, DurationMs bigint NOT NULL);

-- Permission and audit tables. Repeated startup preserves data and checkbox choices.
IF OBJECT_ID('dbo.AspNetRoleClaims','U') IS NULL
    CREATE TABLE dbo.AspNetRoleClaims(
        Id int IDENTITY PRIMARY KEY, RoleId nvarchar(128) NOT NULL REFERENCES dbo.AspNetRoles(Id),
        ClaimType nvarchar(100) NOT NULL, ClaimValue nvarchar(160) NOT NULL,
        UNIQUE(RoleId,ClaimType,ClaimValue));

IF OBJECT_ID('dbo.PermissionSeeds','U') IS NULL
    CREATE TABLE dbo.PermissionSeeds(RoleId nvarchar(128) PRIMARY KEY REFERENCES dbo.AspNetRoles(Id));

IF OBJECT_ID('dbo.AuditLogs','U') IS NULL
BEGIN
    CREATE TABLE dbo.AuditLogs(
        Id bigint PRIMARY KEY, TimestampUtc datetime2(7) NOT NULL, ActorUserId nvarchar(128),
        ActorRole nvarchar(128), ActorEmail nvarchar(256), Action nvarchar(80) NOT NULL,
        EntityType nvarchar(80) NOT NULL, EntityId nvarchar(128), InstitutionId int,
        IpAddress nvarchar(64), Details nvarchar(max) NOT NULL CHECK(ISJSON(Details)=1),
        Outcome varchar(10) NOT NULL CHECK(Outcome IN ('Success','Denied','Failed')),
        PreviousHash char(64) NOT NULL UNIQUE, Hash char(64) NOT NULL UNIQUE);
    CREATE INDEX IX_Audit_Date ON dbo.AuditLogs(TimestampUtc DESC,Id DESC);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_Ledger_PreviousHash' AND object_id=OBJECT_ID('dbo.LedgerEntries'))
    CREATE UNIQUE INDEX UX_Ledger_PreviousHash ON dbo.LedgerEntries(PreviousHash);

IF COL_LENGTH('dbo.LedgerEntries','HashVersion') IS NULL
    ALTER TABLE dbo.LedgerEntries ADD HashVersion int NOT NULL DEFAULT 1;

-- Legacy private key storage is retired. Back up existing databases before upgrading.
IF COL_LENGTH('dbo.InstitutionKeys','EncryptedPrivateKey') IS NOT NULL
BEGIN
    UPDATE dbo.InstitutionKeys SET IsActive=0;
    ALTER TABLE dbo.InstitutionKeys DROP COLUMN EncryptedPrivateKey;
END;
