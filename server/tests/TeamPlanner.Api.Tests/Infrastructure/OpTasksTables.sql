-- The OpTasks tables Team Planner reads, as OpTasks main 81bd6a3 creates them (columns, keys,
-- defaults; no foreign keys). Generated from a database migrated by OpTasks; used only by the tests.
IF SCHEMA_ID(N'files') IS NULL EXEC(N'CREATE SCHEMA [files]');
IF SCHEMA_ID(N'identity') IS NULL EXEC(N'CREATE SCHEMA [identity]');
IF SCHEMA_ID(N'organization') IS NULL EXEC(N'CREATE SCHEMA [organization]');
IF SCHEMA_ID(N'projects') IS NULL EXEC(N'CREATE SCHEMA [projects]');
CREATE TABLE [identity].[Companies] (
    [Id] uniqueidentifier NOT NULL,
    [TenantId] uniqueidentifier NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Kind] nvarchar(32) NOT NULL,
    [CreatedAt] datetimeoffset NOT NULL,
    CONSTRAINT [PK_Companies] PRIMARY KEY ([Id])
);
CREATE UNIQUE INDEX [IX_Companies_TenantId_Name] ON [identity].[Companies] ([TenantId], [Name]);
CREATE TABLE [identity].[Users] (
    [Id] uniqueidentifier NOT NULL,
    [TenantId] uniqueidentifier NOT NULL,
    [CompanyId] uniqueidentifier NOT NULL,
    [DepartmentId] uniqueidentifier NULL,
    [Email] nvarchar(320) NOT NULL,
    [NormalizedEmail] nvarchar(320) NOT NULL,
    [DisplayName] nvarchar(200) NOT NULL,
    [Language] nvarchar(10) NOT NULL DEFAULT (N'en'),
    [PasswordHash] nvarchar(512) NULL,
    [Status] nvarchar(32) NOT NULL,
    [IsAdmin] bit NOT NULL,
    [IsManager] bit NOT NULL,
    [FailedLoginCount] int NOT NULL,
    [LockoutEndsAt] datetimeoffset NULL,
    [LastLoginAt] datetimeoffset NULL,
    [PasswordChangedAt] datetimeoffset NULL,
    [CreatedAt] datetimeoffset NOT NULL,
    [CreatedByUserId] uniqueidentifier NULL,
    [DeactivatedAt] datetimeoffset NULL,
    [RowVersion] timestamp NOT NULL,
    [EmailOnChecks] bit NOT NULL DEFAULT (CONVERT([bit],(0))),
    [EmailOnPermits] bit NOT NULL DEFAULT (CONVERT([bit],(1))),
    [EmailOnTasks] bit NOT NULL DEFAULT (CONVERT([bit],(1))),
    [IsMasterAdmin] bit NOT NULL DEFAULT (CONVERT([bit],(0))),
    [FirstName] nvarchar(200) NOT NULL DEFAULT (N''),
    [LastName] nvarchar(200) NOT NULL DEFAULT (N''),
    [DefaultProjectId] uniqueidentifier NULL,
    [RemovedAt] datetimeoffset NULL,
    [WorldDepartment] nvarchar(120) NULL,
    [HomeDepartment] nvarchar(200) NULL,
    [HomeSignInAt] datetimeoffset NULL,
    [EmailOnLostAndDamage] bit NOT NULL DEFAULT (CONVERT([bit],(1))),
    CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
);
CREATE UNIQUE INDEX [IX_Users_NormalizedEmail] ON [identity].[Users] ([NormalizedEmail]);
CREATE TABLE [identity].[Departments] (
    [Id] uniqueidentifier NOT NULL,
    [TenantId] uniqueidentifier NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [ParentId] uniqueidentifier NULL,
    [Code] nvarchar(20) NOT NULL DEFAULT (N''),
    [WorksInAllProjects] bit NOT NULL DEFAULT (CONVERT([bit],(0))),
    CONSTRAINT [PK_Departments] PRIMARY KEY ([Id])
);
CREATE UNIQUE INDEX [IX_Departments_TenantId_ParentId_Name] ON [identity].[Departments] ([TenantId], [ParentId], [Name]);
CREATE UNIQUE INDEX [IX_Departments_TenantId_Code] ON [identity].[Departments] ([TenantId], [Code]) WHERE ([Code]<>N'');
CREATE TABLE [identity].[DepartmentHeads] (
    [DepartmentId] uniqueidentifier NOT NULL,
    [UserId] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_DepartmentHeads] PRIMARY KEY ([DepartmentId], [UserId])
);
CREATE TABLE [projects].[Projects] (
    [Id] uniqueidentifier NOT NULL,
    [TenantId] uniqueidentifier NOT NULL,
    [Code] nvarchar(20) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Customer] nvarchar(200) NULL,
    [Site] nvarchar(200) NULL,
    [Status] nvarchar(32) NOT NULL,
    [CreatedAt] datetimeoffset NOT NULL,
    [CreatedByUserId] uniqueidentifier NOT NULL,
    [RowVersion] timestamp NOT NULL,
    [CustomerLogoFileId] uniqueidentifier NULL,
    [Number] nvarchar(50) NULL,
    [Modules] nvarchar(400) NULL,
    [Milestones] nvarchar(max) NULL,
    [CustomerInitials] nvarchar(10) NULL,
    [InUse] bit NOT NULL DEFAULT (CONVERT([bit],(1))),
    [LeadingEntity] nvarchar(20) NULL,
    [OmittedRoles] nvarchar(max) NULL,
    [DurrOnlyKinds] nvarchar(200) NULL,
    CONSTRAINT [PK_Projects] PRIMARY KEY ([Id])
);
CREATE UNIQUE INDEX [IX_Projects_TenantId_Code] ON [projects].[Projects] ([TenantId], [Code]);
CREATE TABLE [organization].[ProjectStandards] (
    [TenantId] uniqueidentifier NOT NULL,
    [Trades] nvarchar(max) NOT NULL,
    [Roles] nvarchar(400) NOT NULL,
    [UpdatedAt] datetimeoffset NOT NULL,
    [UpdatedByUserId] uniqueidentifier NOT NULL,
    [RoleItems] nvarchar(max) NULL,
    [TradeItems] nvarchar(max) NULL,
    [TradeCategories] nvarchar(max) NULL,
    [Milestones] nvarchar(max) NULL,
    [DurrOnlyKinds] nvarchar(200) NULL,
    CONSTRAINT [PK_ProjectStandards] PRIMARY KEY ([TenantId])
);
CREATE TABLE [files].[StoredFiles] (
    [Id] uniqueidentifier NOT NULL,
    [TenantId] uniqueidentifier NOT NULL,
    [Container] nvarchar(32) NOT NULL,
    [BlobName] nvarchar(400) NOT NULL,
    [ContentType] nvarchar(128) NOT NULL,
    [OriginalFileName] nvarchar(260) NULL,
    [SizeBytes] bigint NOT NULL,
    [Sha256] binary(32) NOT NULL,
    [UploadedByUserId] uniqueidentifier NULL,
    [UploadedAt] datetimeoffset NOT NULL,
    CONSTRAINT [PK_StoredFiles] PRIMARY KEY ([Id])
);
CREATE UNIQUE INDEX [IX_StoredFiles_Container_BlobName] ON [files].[StoredFiles] ([Container], [BlobName]);
