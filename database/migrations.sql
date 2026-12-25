IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] uniqueidentifier NOT NULL,
        [FullName] nvarchar(100) NOT NULL,
        [AccountState] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [DeactivatedAt] datetime2 NULL,
        [DeactivationReason] nvarchar(300) NULL,
        [DeletedAt] datetime2 NULL,
        [ConsentVersion] nvarchar(40) NOT NULL,
        [ConsentAcceptedAt] datetime2 NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(32) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [ActorUserId] uniqueidentifier NULL,
        [Action] nvarchar(60) NOT NULL,
        [EntityType] nvarchar(40) NOT NULL,
        [EntityId] nvarchar(64) NOT NULL,
        [Details] nvarchar(500) NULL,
        [Timestamp] datetime2 NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [BackgroundJobs] (
        [Id] bigint NOT NULL IDENTITY,
        [JobType] nvarchar(40) NOT NULL,
        [Payload] nvarchar(200) NOT NULL,
        [Status] int NOT NULL,
        [Attempts] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [NextAttemptAt] datetime2 NOT NULL,
        [StartedAt] datetime2 NULL,
        [CompletedAt] datetime2 NULL,
        [LastError] nvarchar(1000) NULL,
        CONSTRAINT [PK_BackgroundJobs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [Categories] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(80) NOT NULL,
        [Description] nvarchar(300) NULL,
        [ParentId] int NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_Categories] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Categories_Categories_ParentId] FOREIGN KEY ([ParentId]) REFERENCES [Categories] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [Locations] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [NormalizedName] nvarchar(120) NOT NULL,
        [AreaOrCity] nvarchar(120) NULL,
        [NormalizedArea] nvarchar(120) NOT NULL,
        [Latitude] float NULL,
        [Longitude] float NULL,
        [IsCurated] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Locations] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Locations_Coordinates] CHECK ((Latitude IS NULL AND Longitude IS NULL) OR (Latitude BETWEEN -90 AND 90 AND Longitude BETWEEN -180 AND 180))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [MatchingConfigurations] (
        [Id] int NOT NULL,
        [TextWeight] float NOT NULL,
        [CategoryWeight] float NOT NULL,
        [LocationWeight] float NOT NULL,
        [AttributeWeight] float NOT NULL,
        [DateWeight] float NOT NULL,
        [Threshold] float NOT NULL,
        [DateWindowDays] int NOT NULL,
        [DateToleranceDays] int NOT NULL,
        [LocationRadiusKm] float NOT NULL,
        [RelatedCategoryScore] float NOT NULL,
        [MaxCandidatesPerReport] int NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [UpdatedByUserId] uniqueidentifier NULL,
        CONSTRAINT [PK_MatchingConfigurations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [OneTimeCodes] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NULL,
        [Purpose] int NOT NULL,
        [CodeHash] nvarchar(64) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [FailedAttempts] int NOT NULL,
        [ConsumedAt] datetime2 NULL,
        CONSTRAINT [PK_OneTimeCodes] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [ReportStatuses] (
        [Id] int NOT NULL,
        [StatusName] nvarchar(30) NOT NULL,
        [AppliesTo] nvarchar(10) NOT NULL,
        CONSTRAINT [PK_ReportStatuses] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [ReportStatusHistory] (
        [Id] bigint NOT NULL IDENTITY,
        [ItemType] int NOT NULL,
        [ItemId] int NOT NULL,
        [FromStatus] int NULL,
        [ToStatus] int NOT NULL,
        [ChangedByUserId] uniqueidentifier NULL,
        [Note] nvarchar(300) NULL,
        [ChangedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ReportStatusHistory] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] uniqueidentifier NOT NULL,
        [RoleId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] uniqueidentifier NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [Notifications] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] uniqueidentifier NOT NULL,
        [Type] int NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Message] nvarchar(500) NOT NULL,
        [RelatedEntityType] nvarchar(30) NULL,
        [RelatedEntityId] nvarchar(64) NULL,
        [IsRead] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [DedupeKey] nvarchar(120) NOT NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Notifications_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [RefreshTokens] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TokenHash] nvarchar(64) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [RevokedAt] datetime2 NULL,
        [ReplacedById] uniqueidentifier NULL,
        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [FoundItems] (
        [Id] int NOT NULL IDENTITY,
        [FoundDate] date NOT NULL,
        [HoldingArrangement] int NOT NULL,
        [HoldingLocation] nvarchar(200) NULL,
        [WithheldDetails] nvarchar(500) NULL,
        [VerificationQuestion] nvarchar(200) NULL,
        [UserId] uniqueidentifier NOT NULL,
        [CategoryId] int NOT NULL,
        [LocationId] int NULL,
        [PlaceDetail] nvarchar(200) NULL,
        [StatusId] int NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [Color] nvarchar(60) NULL,
        [Brand] nvarchar(60) NULL,
        [Model] nvarchar(60) NULL,
        [Material] nvarchar(60) NULL,
        [Size] nvarchar(60) NULL,
        [IdentifyingMarks] nvarchar(500) NULL,
        [UniqueIdentifierType] int NULL,
        [UniqueIdentifierHash] nvarchar(64) NULL,
        [UniqueIdentifierHint] nvarchar(20) NULL,
        [PreferredContactMethod] int NOT NULL,
        [SearchTitle] nvarchar(400) NOT NULL,
        [SearchText] nvarchar(4000) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [ClosedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL,
        [DeletedAt] datetime2 NULL,
        [ModerationNote] nvarchar(300) NULL,
        CONSTRAINT [PK_FoundItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FoundItems_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_FoundItems_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [Categories] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_FoundItems_Locations_LocationId] FOREIGN KEY ([LocationId]) REFERENCES [Locations] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_FoundItems_ReportStatuses_StatusId] FOREIGN KEY ([StatusId]) REFERENCES [ReportStatuses] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [LostItems] (
        [Id] int NOT NULL IDENTITY,
        [LostDate] date NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [CategoryId] int NOT NULL,
        [LocationId] int NULL,
        [PlaceDetail] nvarchar(200) NULL,
        [StatusId] int NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [Color] nvarchar(60) NULL,
        [Brand] nvarchar(60) NULL,
        [Model] nvarchar(60) NULL,
        [Material] nvarchar(60) NULL,
        [Size] nvarchar(60) NULL,
        [IdentifyingMarks] nvarchar(500) NULL,
        [UniqueIdentifierType] int NULL,
        [UniqueIdentifierHash] nvarchar(64) NULL,
        [UniqueIdentifierHint] nvarchar(20) NULL,
        [PreferredContactMethod] int NOT NULL,
        [SearchTitle] nvarchar(400) NOT NULL,
        [SearchText] nvarchar(4000) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [ClosedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL,
        [DeletedAt] datetime2 NULL,
        [ModerationNote] nvarchar(300) NULL,
        CONSTRAINT [PK_LostItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LostItems_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LostItems_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [Categories] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LostItems_Locations_LocationId] FOREIGN KEY ([LocationId]) REFERENCES [Locations] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LostItems_ReportStatuses_StatusId] FOREIGN KEY ([StatusId]) REFERENCES [ReportStatuses] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [Claims] (
        [Id] int NOT NULL IDENTITY,
        [LostItemId] int NULL,
        [FoundItemId] int NULL,
        [ClaimantUserId] uniqueidentifier NOT NULL,
        [MatchId] int NULL,
        [Message] nvarchar(1000) NOT NULL,
        [VerificationAnswer] nvarchar(500) NULL,
        [Status] int NOT NULL,
        [ResponseNote] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [RespondedAt] datetime2 NULL,
        CONSTRAINT [PK_Claims] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Claims_OneParent] CHECK ((LostItemId IS NOT NULL AND FoundItemId IS NULL) OR (LostItemId IS NULL AND FoundItemId IS NOT NULL)),
        CONSTRAINT [FK_Claims_AspNetUsers_ClaimantUserId] FOREIGN KEY ([ClaimantUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Claims_FoundItems_FoundItemId] FOREIGN KEY ([FoundItemId]) REFERENCES [FoundItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Claims_LostItems_LostItemId] FOREIGN KEY ([LostItemId]) REFERENCES [LostItems] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [ItemImages] (
        [Id] uniqueidentifier NOT NULL,
        [LostItemId] int NULL,
        [FoundItemId] int NULL,
        [StorageKey] nvarchar(200) NOT NULL,
        [ContentType] nvarchar(50) NOT NULL,
        [SizeBytes] bigint NOT NULL,
        [UploadedByUserId] uniqueidentifier NOT NULL,
        [UploadedAt] datetime2 NOT NULL,
        [IsRemoved] bit NOT NULL,
        [RemovedByUserId] uniqueidentifier NULL,
        [RemovedAt] datetime2 NULL,
        [RemovalReason] nvarchar(300) NULL,
        CONSTRAINT [PK_ItemImages] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ItemImages_OneParent] CHECK ((LostItemId IS NOT NULL AND FoundItemId IS NULL) OR (LostItemId IS NULL AND FoundItemId IS NOT NULL)),
        CONSTRAINT [FK_ItemImages_FoundItems_FoundItemId] FOREIGN KEY ([FoundItemId]) REFERENCES [FoundItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ItemImages_LostItems_LostItemId] FOREIGN KEY ([LostItemId]) REFERENCES [LostItems] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [Matches] (
        [Id] int NOT NULL IDENTITY,
        [LostItemId] int NOT NULL,
        [FoundItemId] int NOT NULL,
        [MatchScore] float NOT NULL,
        [CategoryScore] float NOT NULL,
        [TextScore] float NOT NULL,
        [LocationScore] float NULL,
        [DateScore] float NOT NULL,
        [AttributeScore] float NULL,
        [IdentifierMatch] bit NOT NULL,
        [EvidenceJson] nvarchar(4000) NOT NULL,
        [MatchStatus] int NOT NULL,
        [LostOwnerResponse] int NOT NULL,
        [FoundOwnerResponse] int NOT NULL,
        [GeneratedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [SettingsVersion] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_Matches] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Matches_Score] CHECK (MatchScore >= 0 AND MatchScore <= 1),
        CONSTRAINT [FK_Matches_FoundItems_FoundItemId] FOREIGN KEY ([FoundItemId]) REFERENCES [FoundItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Matches_LostItems_LostItemId] FOREIGN KEY ([LostItemId]) REFERENCES [LostItems] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE TABLE [ReportFlags] (
        [Id] int NOT NULL IDENTITY,
        [ReportedByUserId] uniqueidentifier NOT NULL,
        [LostItemId] int NULL,
        [FoundItemId] int NULL,
        [Reason] int NOT NULL,
        [Details] nvarchar(500) NOT NULL,
        [ReviewStatus] int NOT NULL,
        [ReviewedByUserId] uniqueidentifier NULL,
        [ReviewedAt] datetime2 NULL,
        [ReviewOutcome] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ReportFlags] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ReportFlags_OneParent] CHECK ((LostItemId IS NOT NULL AND FoundItemId IS NULL) OR (LostItemId IS NULL AND FoundItemId IS NOT NULL)),
        CONSTRAINT [FK_ReportFlags_AspNetUsers_ReportedByUserId] FOREIGN KEY ([ReportedByUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ReportFlags_FoundItems_FoundItemId] FOREIGN KEY ([FoundItemId]) REFERENCES [FoundItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ReportFlags_LostItems_LostItemId] FOREIGN KEY ([LostItemId]) REFERENCES [LostItems] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Description', N'IsActive', N'Name', N'ParentId', N'SortOrder') AND [object_id] = OBJECT_ID(N'[Categories]'))
        SET IDENTITY_INSERT [Categories] ON;
    EXEC(N'INSERT INTO [Categories] ([Id], [Description], [IsActive], [Name], [ParentId], [SortOrder])
    VALUES (1, N''Phones, computers and other electronic devices'', CAST(1 AS bit), N''Electronics'', NULL, 10),
    (2, N''Identity documents, bank cards and papers'', CAST(1 AS bit), N''Documents & cards'', NULL, 20),
    (3, N''Keys, key cards and fobs'', CAST(1 AS bit), N''Keys'', NULL, 30),
    (4, N''Bags, backpacks and luggage'', CAST(1 AS bit), N''Bags & luggage'', NULL, 40),
    (5, N''Wallets, glasses, watches and jewellery'', CAST(1 AS bit), N''Personal accessories'', NULL, 50),
    (6, N''Clothing and footwear'', CAST(1 AS bit), N''Clothing'', NULL, 60),
    (7, N''Books, notebooks and stationery'', CAST(1 AS bit), N''Books & stationery'', NULL, 70),
    (8, N''Sports equipment, bicycles and instruments'', CAST(1 AS bit), N''Sports & leisure'', NULL, 80),
    (9, N''Items that do not fit another category'', CAST(1 AS bit), N''Other'', NULL, 90)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Description', N'IsActive', N'Name', N'ParentId', N'SortOrder') AND [object_id] = OBJECT_ID(N'[Categories]'))
        SET IDENTITY_INSERT [Categories] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'AttributeWeight', N'CategoryWeight', N'DateToleranceDays', N'DateWeight', N'DateWindowDays', N'LocationRadiusKm', N'LocationWeight', N'MaxCandidatesPerReport', N'RelatedCategoryScore', N'TextWeight', N'Threshold', N'UpdatedAt', N'UpdatedByUserId') AND [object_id] = OBJECT_ID(N'[MatchingConfigurations]'))
        SET IDENTITY_INSERT [MatchingConfigurations] ON;
    EXEC(N'INSERT INTO [MatchingConfigurations] ([Id], [AttributeWeight], [CategoryWeight], [DateToleranceDays], [DateWeight], [DateWindowDays], [LocationRadiusKm], [LocationWeight], [MaxCandidatesPerReport], [RelatedCategoryScore], [TextWeight], [Threshold], [UpdatedAt], [UpdatedByUserId])
    VALUES (1, 0.14999999999999999E0, 0.20000000000000001E0, 2, 0.14999999999999999E0, 30, 5.0E0, 0.20000000000000001E0, 20, 0.5E0, 0.29999999999999999E0, 0.55000000000000004E0, ''2026-11-27T00:00:00.0000000Z'', NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'AttributeWeight', N'CategoryWeight', N'DateToleranceDays', N'DateWeight', N'DateWindowDays', N'LocationRadiusKm', N'LocationWeight', N'MaxCandidatesPerReport', N'RelatedCategoryScore', N'TextWeight', N'Threshold', N'UpdatedAt', N'UpdatedByUserId') AND [object_id] = OBJECT_ID(N'[MatchingConfigurations]'))
        SET IDENTITY_INSERT [MatchingConfigurations] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'AppliesTo', N'StatusName') AND [object_id] = OBJECT_ID(N'[ReportStatuses]'))
        SET IDENTITY_INSERT [ReportStatuses] ON;
    EXEC(N'INSERT INTO [ReportStatuses] ([Id], [AppliesTo], [StatusName])
    VALUES (1, N''Both'', N''Active''),
    (2, N''Both'', N''Matched''),
    (3, N''Both'', N''Claimed''),
    (4, N''Both'', N''Recovered''),
    (5, N''Both'', N''Withdrawn''),
    (6, N''Both'', N''Removed'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'AppliesTo', N'StatusName') AND [object_id] = OBJECT_ID(N'[ReportStatuses]'))
        SET IDENTITY_INSERT [ReportStatuses] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Description', N'IsActive', N'Name', N'ParentId', N'SortOrder') AND [object_id] = OBJECT_ID(N'[Categories]'))
        SET IDENTITY_INSERT [Categories] ON;
    EXEC(N'INSERT INTO [Categories] ([Id], [Description], [IsActive], [Name], [ParentId], [SortOrder])
    VALUES (11, NULL, CAST(1 AS bit), N''Mobile phones'', 1, 1),
    (12, NULL, CAST(1 AS bit), N''Tablets'', 1, 2),
    (13, NULL, CAST(1 AS bit), N''Laptops'', 1, 3),
    (14, NULL, CAST(1 AS bit), N''Headphones & earbuds'', 1, 4),
    (15, NULL, CAST(1 AS bit), N''Chargers & cables'', 1, 5),
    (16, NULL, CAST(1 AS bit), N''Cameras'', 1, 6),
    (17, NULL, CAST(1 AS bit), N''Smartwatches & wearables'', 1, 7),
    (21, NULL, CAST(1 AS bit), N''Identity cards'', 2, 1),
    (22, NULL, CAST(1 AS bit), N''Passports'', 2, 2),
    (23, NULL, CAST(1 AS bit), N''Bank & payment cards'', 2, 3),
    (24, NULL, CAST(1 AS bit), N''Student & staff cards'', 2, 4),
    (25, NULL, CAST(1 AS bit), N''Driving licences'', 2, 5),
    (26, NULL, CAST(1 AS bit), N''Certificates & papers'', 2, 6),
    (31, NULL, CAST(1 AS bit), N''House keys'', 3, 1),
    (32, NULL, CAST(1 AS bit), N''Vehicle keys'', 3, 2),
    (33, NULL, CAST(1 AS bit), N''Access cards & fobs'', 3, 3),
    (41, NULL, CAST(1 AS bit), N''Backpacks'', 4, 1),
    (42, NULL, CAST(1 AS bit), N''Handbags'', 4, 2),
    (43, NULL, CAST(1 AS bit), N''Suitcases & travel bags'', 4, 3),
    (44, NULL, CAST(1 AS bit), N''Laptop bags'', 4, 4),
    (51, NULL, CAST(1 AS bit), N''Wallets & purses'', 5, 1),
    (52, NULL, CAST(1 AS bit), N''Glasses & sunglasses'', 5, 2),
    (53, NULL, CAST(1 AS bit), N''Watches'', 5, 3),
    (54, NULL, CAST(1 AS bit), N''Jewellery'', 5, 4),
    (55, NULL, CAST(1 AS bit), N''Umbrellas'', 5, 5),
    (61, NULL, CAST(1 AS bit), N''Jackets & coats'', 6, 1),
    (62, NULL, CAST(1 AS bit), N''Hats, scarves & gloves'', 6, 2),
    (63, NULL, CAST(1 AS bit), N''Shoes'', 6, 3),
    (64, NULL, CAST(1 AS bit), N''Other clothing'', 6, 4),
    (71, NULL, CAST(1 AS bit), N''Books'', 7, 1),
    (72, NULL, CAST(1 AS bit), N''Notebooks'', 7, 2),
    (73, NULL, CAST(1 AS bit), N''Pens & stationery'', 7, 3),
    (81, NULL, CAST(1 AS bit), N''Sports equipment'', 8, 1),
    (82, NULL, CAST(1 AS bit), N''Bicycles & accessories'', 8, 2),
    (83, NULL, CAST(1 AS bit), N''Musical instruments'', 8, 3),
    (91, NULL, CAST(1 AS bit), N''Other items'', 9, 1)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Description', N'IsActive', N'Name', N'ParentId', N'SortOrder') AND [object_id] = OBJECT_ID(N'[Categories]'))
        SET IDENTITY_INSERT [Categories] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUsers_AccountState] ON [AspNetUsers] ([AccountState]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUsers_CreatedAt] ON [AspNetUsers] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_ActorUserId] ON [AuditLogs] ([ActorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityType_EntityId] ON [AuditLogs] ([EntityType], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_Timestamp] ON [AuditLogs] ([Timestamp]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BackgroundJobs_Status_NextAttemptAt] ON [BackgroundJobs] ([Status], [NextAttemptAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Categories_Name] ON [Categories] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Categories_ParentId] ON [Categories] ([ParentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_ClaimantUserId_Status] ON [Claims] ([ClaimantUserId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_FoundItemId] ON [Claims] ([FoundItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_LostItemId] ON [Claims] ([LostItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_Blocking] ON [FoundItems] ([StatusId], [IsDeleted], [CategoryId], [FoundDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_CategoryId] ON [FoundItems] ([CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_ClosedAt] ON [FoundItems] ([ClosedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_CreatedAt] ON [FoundItems] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_LocationId] ON [FoundItems] ([LocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_UniqueIdentifierHash] ON [FoundItems] ([UniqueIdentifierHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FoundItems_UserId_IsDeleted] ON [FoundItems] ([UserId], [IsDeleted]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ItemImages_FoundItemId] ON [ItemImages] ([FoundItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ItemImages_LostItemId] ON [ItemImages] ([LostItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Locations_IsCurated] ON [Locations] ([IsCurated]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Locations_NormalizedName_NormalizedArea] ON [Locations] ([NormalizedName], [NormalizedArea]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_Blocking] ON [LostItems] ([StatusId], [IsDeleted], [CategoryId], [LostDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_CategoryId] ON [LostItems] ([CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_ClosedAt] ON [LostItems] ([ClosedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_CreatedAt] ON [LostItems] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_LocationId] ON [LostItems] ([LocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_UniqueIdentifierHash] ON [LostItems] ([UniqueIdentifierHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LostItems_UserId_IsDeleted] ON [LostItems] ([UserId], [IsDeleted]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Matches_FoundItemId] ON [Matches] ([FoundItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Matches_LostItemId_FoundItemId] ON [Matches] ([LostItemId], [FoundItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Matches_MatchStatus] ON [Matches] ([MatchStatus]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Notifications_UserId_DedupeKey] ON [Notifications] ([UserId], [DedupeKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Notifications_UserId_IsRead_CreatedAt] ON [Notifications] ([UserId], [IsRead], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OneTimeCodes_CodeHash] ON [OneTimeCodes] ([CodeHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OneTimeCodes_UserId_Purpose] ON [OneTimeCodes] ([UserId], [Purpose]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefreshTokens_TokenHash] ON [RefreshTokens] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_UserId] ON [RefreshTokens] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReportFlags_FoundItemId] ON [ReportFlags] ([FoundItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReportFlags_LostItemId] ON [ReportFlags] ([LostItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReportFlags_ReportedByUserId] ON [ReportFlags] ([ReportedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReportFlags_ReviewStatus_CreatedAt] ON [ReportFlags] ([ReviewStatus], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReportStatusHistory_ItemType_ItemId] ON [ReportStatusHistory] ([ItemType], [ItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127084517_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127084517_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203144652_OneAcceptedClaimAndDurableEmail'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[BackgroundJobs]') AND [c].[name] = N'Payload');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [BackgroundJobs] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [BackgroundJobs] ALTER COLUMN [Payload] nvarchar(1000) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203144652_OneAcceptedClaimAndDurableEmail'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Claims_OneAcceptedPerFoundItem] ON [Claims] ([FoundItemId]) WHERE [Status] = 1 AND [FoundItemId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203144652_OneAcceptedClaimAndDurableEmail'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Claims_OneAcceptedPerLostItem] ON [Claims] ([LostItemId]) WHERE [Status] = 1 AND [LostItemId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203144652_OneAcceptedClaimAndDurableEmail'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203144652_OneAcceptedClaimAndDurableEmail', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    DROP INDEX [IX_Locations_NormalizedName_NormalizedArea] ON [Locations];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [LostItems] ADD [HiddenPendingReview] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [FoundItems] ADD [HiddenPendingReview] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [Claims] ADD [SharedClaimantEmail] nvarchar(256) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [Claims] ADD [SharedClaimantName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [Claims] ADD [SharedClaimantPhone] nvarchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [Claims] ADD [SharedOwnerEmail] nvarchar(256) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [Claims] ADD [SharedOwnerName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    ALTER TABLE [Claims] ADD [SharedOwnerPhone] nvarchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Locations_NormalizedName_NormalizedArea] ON [Locations] ([NormalizedName], [NormalizedArea]) WHERE [IsCurated] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    UPDATE c SET c.Status = 4 FROM Claims c LEFT JOIN LostItems l ON l.Id = c.LostItemId LEFT JOIN FoundItems f ON f.Id = c.FoundItemId WHERE c.Status = 1 AND (l.IsDeleted = 1 OR f.IsDeleted = 1);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223063100_ReviewFixes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261223063100_ReviewFixes', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [ReportReason] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [OneTimeCodes] ADD [Subject] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [FoundItems] ADD [Questions] nvarchar(max) NOT NULL DEFAULT N'[]';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [Answers] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [ContactMethod] int NOT NULL DEFAULT 2;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [HandedOverAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [IdentifierCheck] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [IsFraudulent] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [ModeratedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [ModerationNote] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [ReportedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    ALTER TABLE [Claims] ADD [ReportedByUserId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    EXEC(N'UPDATE FoundItems SET Questions = N''["'' + STRING_ESCAPE(VerificationQuestion, ''json'') + N''"]'' WHERE VerificationQuestion IS NOT NULL');
    EXEC(N'UPDATE c SET c.Answers = CASE WHEN c.VerificationAnswer IS NULL THEN N''[]'' ELSE
        N''[{"Question":"'' + STRING_ESCAPE(ISNULL(f.VerificationQuestion, N''Something that is not in the listing''), ''json'') +
        N''","Answer":"'' + STRING_ESCAPE(c.VerificationAnswer, ''json'') + N''","Matches":null}]'' END
        FROM Claims c LEFT JOIN FoundItems f ON f.Id = c.FoundItemId');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[FoundItems]') AND [c].[name] = N'VerificationQuestion');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [FoundItems] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [FoundItems] DROP COLUMN [VerificationQuestion];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Claims]') AND [c].[name] = N'VerificationAnswer');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Claims] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [Claims] DROP COLUMN [VerificationAnswer];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    CREATE TABLE [ClaimMessages] (
        [Id] bigint NOT NULL IDENTITY,
        [ClaimId] int NOT NULL,
        [SenderUserId] uniqueidentifier NOT NULL,
        [Body] nvarchar(1000) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ClaimMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ClaimMessages_AspNetUsers_SenderUserId] FOREIGN KEY ([SenderUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ClaimMessages_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    CREATE INDEX [IX_ClaimMessages_ClaimId_CreatedAt] ON [ClaimMessages] ([ClaimId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    CREATE INDEX [IX_ClaimMessages_SenderUserId] ON [ClaimMessages] ([SenderUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223065933_ClaimVerification'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261223065933_ClaimVerification', N'10.0.16');
END;

COMMIT;
GO

