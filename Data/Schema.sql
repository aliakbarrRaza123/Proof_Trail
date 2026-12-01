-- Initial SQL Server schema. Executed transactionally by DatabaseSetup, without EF migrations.
-- Additive upgrades below also run against existing ProofTrail databases.
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
    THROW 50001, 'This database belongs to an EF version. Choose a new database name; do not overwrite it.', 1;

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
