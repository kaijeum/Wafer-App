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
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [FullName] nvarchar(100) NOT NULL,
        [SchoolOrCompany] nvarchar(120) NOT NULL,
        [CommuterType] nvarchar(30) NOT NULL,
        [IdCardImagePath] nvarchar(max) NULL,
        [VerificationStatus] nvarchar(20) NOT NULL,
        [TrustRating] float NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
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
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(128) NOT NULL,
        [ProviderKey] nvarchar(128) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(128) NOT NULL,
        [Name] nvarchar(128) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [RideSessions] (
        [Id] int NOT NULL IDENTITY,
        [HostUserId] nvarchar(450) NOT NULL,
        [OriginHub] nvarchar(150) NOT NULL,
        [DestinationHub] nvarchar(150) NOT NULL,
        [PickupLatitude] float NOT NULL,
        [PickupLongitude] float NOT NULL,
        [DropoffLatitude] float NOT NULL,
        [DropoffLongitude] float NOT NULL,
        [DepartureTime] datetime2 NOT NULL,
        [MaxSeats] int NOT NULL,
        [EstimatedTotalFare] decimal(10,2) NOT NULL,
        [RideProvider] nvarchar(50) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_RideSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RideSessions_AspNetUsers_HostUserId] FOREIGN KEY ([HostUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [ChatMessages] (
        [Id] int NOT NULL IDENTITY,
        [RideSessionId] int NOT NULL,
        [SenderUserId] nvarchar(450) NOT NULL,
        [Content] nvarchar(1000) NOT NULL,
        [SentAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ChatMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ChatMessages_AspNetUsers_SenderUserId] FOREIGN KEY ([SenderUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ChatMessages_RideSessions_RideSessionId] FOREIGN KEY ([RideSessionId]) REFERENCES [RideSessions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [MatchParticipants] (
        [Id] int NOT NULL IDENTITY,
        [RideSessionId] int NOT NULL,
        [PassengerUserId] nvarchar(450) NOT NULL,
        [SplitAmount] decimal(10,2) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [CurrentCrumbLat] float NULL,
        [CurrentCrumbLng] float NULL,
        [JoinedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_MatchParticipants] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MatchParticipants_AspNetUsers_PassengerUserId] FOREIGN KEY ([PassengerUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MatchParticipants_RideSessions_RideSessionId] FOREIGN KEY ([RideSessionId]) REFERENCES [RideSessions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE TABLE [SafetyReports] (
        [Id] int NOT NULL IDENTITY,
        [RideSessionId] int NOT NULL,
        [ReporterUserId] nvarchar(450) NOT NULL,
        [ReportedUserId] nvarchar(450) NOT NULL,
        [Reason] nvarchar(150) NOT NULL,
        [Description] nvarchar(1000) NULL,
        [IsResolved] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_SafetyReports] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SafetyReports_AspNetUsers_ReportedUserId] FOREIGN KEY ([ReportedUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_SafetyReports_AspNetUsers_ReporterUserId] FOREIGN KEY ([ReporterUserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_SafetyReports_RideSessions_RideSessionId] FOREIGN KEY ([RideSessionId]) REFERENCES [RideSessions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_ChatMessages_RideSessionId] ON [ChatMessages] ([RideSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_ChatMessages_SenderUserId] ON [ChatMessages] ([SenderUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_MatchParticipants_PassengerUserId] ON [MatchParticipants] ([PassengerUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_MatchParticipants_RideSessionId] ON [MatchParticipants] ([RideSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_RideSessions_HostUserId] ON [RideSessions] ([HostUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_SafetyReports_ReportedUserId] ON [SafetyReports] ([ReportedUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_SafetyReports_ReporterUserId] ON [SafetyReports] ([ReporterUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    CREATE INDEX [IX_SafetyReports_RideSessionId] ON [SafetyReports] ([RideSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122043124_InitialWaferSchema'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261122043124_InitialWaferSchema', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [BoardingPin] nvarchar(6) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [BookingReferenceCode] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [ExactLandmark] nvarchar(150) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [GenderFilter] nvarchar(30) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [PartyCode] nvarchar(12) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [RequiresHostApproval] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [SeaterTier] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [StudentsOnly] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [VerifiedOnly] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Age] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [AvatarUrl] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [BirthDate] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Classification] nvarchar(50) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [EmergencyContactName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [EmergencyContactNumber] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Gender] nvarchar(30) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [IdNumber] nvarchar(50) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201140053_Nov28ProfileAndRideFields'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201140053_Nov28ProfileAndRideFields', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [HostSeat] nvarchar(10) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [LuggageCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [RideSessions] ADD [Notes] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [MatchParticipants] ADD [ChosenSeat] nvarchar(10) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [MatchParticipants] ADD [PaymentMethod] nvarchar(20) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [AutoPaySplits] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Bio] nvarchar(160) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [DestLat] float NOT NULL DEFAULT 0.0E0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [DestLng] float NOT NULL DEFAULT 0.0E0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Destination] nvarchar(160) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Handle] nvarchar(50) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [HomeAddress] nvarchar(160) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Location] nvarchar(160) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Mbti] nvarchar(10) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [PickupLat] float NOT NULL DEFAULT 0.0E0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [PickupLng] float NOT NULL DEFAULT 0.0E0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [SavedPlaceAddress] nvarchar(160) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [SearchRadiusKm] float NOT NULL DEFAULT 0.0E0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [WalletBalance] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [WorkAddress] nvarchar(160) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [Zodiac] nvarchar(20) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    CREATE TABLE [UserMoments] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Content] nvarchar(400) NOT NULL,
        [AccentEmoji] nvarchar(12) NOT NULL,
        [Likes] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_UserMoments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserMoments_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    CREATE TABLE [WalletTransactions] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Type] nvarchar(30) NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [ChannelOrNote] nvarchar(60) NOT NULL,
        [ReferenceCode] nvarchar(24) NOT NULL,
        [Amount] decimal(10,2) NOT NULL,
        [BalanceAfter] decimal(10,2) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WalletTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WalletTransactions_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_UserMoments_UserId] ON [UserMoments] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_WalletTransactions_UserId] ON [WalletTransactions] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218030002_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261218030002_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

