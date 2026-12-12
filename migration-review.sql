CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);

BEGIN TRANSACTION;
CREATE TABLE "AspNetRoles" (
    "Id" nvarchar(450) NOT NULL CONSTRAINT "PK_AspNetRoles" PRIMARY KEY,
    "Name" nvarchar(256) NULL,
    "NormalizedName" nvarchar(256) NULL,
    "ConcurrencyStamp" nvarchar(max) NULL
);

CREATE TABLE "AspNetUsers" (
    "Id" nvarchar(450) NOT NULL CONSTRAINT "PK_AspNetUsers" PRIMARY KEY,
    "FullName" nvarchar(100) NOT NULL,
    "SchoolOrCompany" nvarchar(120) NOT NULL,
    "CommuterType" nvarchar(30) NOT NULL,
    "IdCardImagePath" nvarchar(max) NULL,
    "VerificationStatus" nvarchar(20) NOT NULL,
    "TrustRating" float NOT NULL,
    "CreatedAt" datetime2 NOT NULL,
    "UserName" nvarchar(256) NULL,
    "NormalizedUserName" nvarchar(256) NULL,
    "Email" nvarchar(256) NULL,
    "NormalizedEmail" nvarchar(256) NULL,
    "EmailConfirmed" bit NOT NULL,
    "PasswordHash" nvarchar(max) NULL,
    "SecurityStamp" nvarchar(max) NULL,
    "ConcurrencyStamp" nvarchar(max) NULL,
    "PhoneNumber" nvarchar(max) NULL,
    "PhoneNumberConfirmed" bit NOT NULL,
    "TwoFactorEnabled" bit NOT NULL,
    "LockoutEnd" datetimeoffset NULL,
    "LockoutEnabled" bit NOT NULL,
    "AccessFailedCount" int NOT NULL
);

CREATE TABLE "AspNetRoleClaims" (
    "Id" int NOT NULL CONSTRAINT "PK_AspNetRoleClaims" PRIMARY KEY,
    "RoleId" nvarchar(450) NOT NULL,
    "ClaimType" nvarchar(max) NULL,
    "ClaimValue" nvarchar(max) NULL,
    CONSTRAINT "FK_AspNetRoleClaims_AspNetRoles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "AspNetRoles" ("Id") ON DELETE CASCADE
);

CREATE TABLE "AspNetUserClaims" (
    "Id" int NOT NULL CONSTRAINT "PK_AspNetUserClaims" PRIMARY KEY,
    "UserId" nvarchar(450) NOT NULL,
    "ClaimType" nvarchar(max) NULL,
    "ClaimValue" nvarchar(max) NULL,
    CONSTRAINT "FK_AspNetUserClaims_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE "AspNetUserLogins" (
    "LoginProvider" nvarchar(128) NOT NULL,
    "ProviderKey" nvarchar(128) NOT NULL,
    "ProviderDisplayName" nvarchar(max) NULL,
    "UserId" nvarchar(450) NOT NULL,
    CONSTRAINT "PK_AspNetUserLogins" PRIMARY KEY ("LoginProvider", "ProviderKey"),
    CONSTRAINT "FK_AspNetUserLogins_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE "AspNetUserRoles" (
    "UserId" nvarchar(450) NOT NULL,
    "RoleId" nvarchar(450) NOT NULL,
    CONSTRAINT "PK_AspNetUserRoles" PRIMARY KEY ("UserId", "RoleId"),
    CONSTRAINT "FK_AspNetUserRoles_AspNetRoles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "AspNetRoles" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_AspNetUserRoles_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE "AspNetUserTokens" (
    "UserId" nvarchar(450) NOT NULL,
    "LoginProvider" nvarchar(128) NOT NULL,
    "Name" nvarchar(128) NOT NULL,
    "Value" nvarchar(max) NULL,
    CONSTRAINT "PK_AspNetUserTokens" PRIMARY KEY ("UserId", "LoginProvider", "Name"),
    CONSTRAINT "FK_AspNetUserTokens_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE "RideSessions" (
    "Id" int NOT NULL CONSTRAINT "PK_RideSessions" PRIMARY KEY,
    "HostUserId" nvarchar(450) NOT NULL,
    "OriginHub" nvarchar(150) NOT NULL,
    "DestinationHub" nvarchar(150) NOT NULL,
    "PickupLatitude" float NOT NULL,
    "PickupLongitude" float NOT NULL,
    "DropoffLatitude" float NOT NULL,
    "DropoffLongitude" float NOT NULL,
    "DepartureTime" datetime2 NOT NULL,
    "MaxSeats" int NOT NULL,
    "EstimatedTotalFare" decimal(10,2) NOT NULL,
    "RideProvider" nvarchar(50) NOT NULL,
    "Status" nvarchar(20) NOT NULL,
    "CreatedAt" datetime2 NOT NULL,
    CONSTRAINT "FK_RideSessions_AspNetUsers_HostUserId" FOREIGN KEY ("HostUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
);

CREATE TABLE "ChatMessages" (
    "Id" int NOT NULL CONSTRAINT "PK_ChatMessages" PRIMARY KEY,
    "RideSessionId" int NOT NULL,
    "SenderUserId" nvarchar(450) NOT NULL,
    "Content" nvarchar(1000) NOT NULL,
    "SentAt" datetime2 NOT NULL,
    CONSTRAINT "FK_ChatMessages_AspNetUsers_SenderUserId" FOREIGN KEY ("SenderUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_ChatMessages_RideSessions_RideSessionId" FOREIGN KEY ("RideSessionId") REFERENCES "RideSessions" ("Id") ON DELETE CASCADE
);

CREATE TABLE "MatchParticipants" (
    "Id" int NOT NULL CONSTRAINT "PK_MatchParticipants" PRIMARY KEY,
    "RideSessionId" int NOT NULL,
    "PassengerUserId" nvarchar(450) NOT NULL,
    "SplitAmount" decimal(10,2) NOT NULL,
    "Status" nvarchar(20) NOT NULL,
    "CurrentCrumbLat" float NULL,
    "CurrentCrumbLng" float NULL,
    "JoinedAt" datetime2 NOT NULL,
    CONSTRAINT "FK_MatchParticipants_AspNetUsers_PassengerUserId" FOREIGN KEY ("PassengerUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_MatchParticipants_RideSessions_RideSessionId" FOREIGN KEY ("RideSessionId") REFERENCES "RideSessions" ("Id") ON DELETE CASCADE
);

CREATE TABLE "SafetyReports" (
    "Id" int NOT NULL CONSTRAINT "PK_SafetyReports" PRIMARY KEY,
    "RideSessionId" int NOT NULL,
    "ReporterUserId" nvarchar(450) NOT NULL,
    "ReportedUserId" nvarchar(450) NOT NULL,
    "Reason" nvarchar(150) NOT NULL,
    "Description" nvarchar(1000) NULL,
    "IsResolved" bit NOT NULL,
    "CreatedAt" datetime2 NOT NULL,
    CONSTRAINT "FK_SafetyReports_AspNetUsers_ReportedUserId" FOREIGN KEY ("ReportedUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_SafetyReports_AspNetUsers_ReporterUserId" FOREIGN KEY ("ReporterUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_SafetyReports_RideSessions_RideSessionId" FOREIGN KEY ("RideSessionId") REFERENCES "RideSessions" ("Id") ON DELETE CASCADE
);

CREATE INDEX "IX_AspNetRoleClaims_RoleId" ON "AspNetRoleClaims" ("RoleId");

CREATE UNIQUE INDEX "RoleNameIndex" ON "AspNetRoles" ("NormalizedName") WHERE [NormalizedName] IS NOT NULL;

CREATE INDEX "IX_AspNetUserClaims_UserId" ON "AspNetUserClaims" ("UserId");

CREATE INDEX "IX_AspNetUserLogins_UserId" ON "AspNetUserLogins" ("UserId");

CREATE INDEX "IX_AspNetUserRoles_RoleId" ON "AspNetUserRoles" ("RoleId");

CREATE INDEX "EmailIndex" ON "AspNetUsers" ("NormalizedEmail");

CREATE UNIQUE INDEX "UserNameIndex" ON "AspNetUsers" ("NormalizedUserName") WHERE [NormalizedUserName] IS NOT NULL;

CREATE INDEX "IX_ChatMessages_RideSessionId" ON "ChatMessages" ("RideSessionId");

CREATE INDEX "IX_ChatMessages_SenderUserId" ON "ChatMessages" ("SenderUserId");

CREATE INDEX "IX_MatchParticipants_PassengerUserId" ON "MatchParticipants" ("PassengerUserId");

CREATE INDEX "IX_MatchParticipants_RideSessionId" ON "MatchParticipants" ("RideSessionId");

CREATE INDEX "IX_RideSessions_HostUserId" ON "RideSessions" ("HostUserId");

CREATE INDEX "IX_SafetyReports_ReportedUserId" ON "SafetyReports" ("ReportedUserId");

CREATE INDEX "IX_SafetyReports_ReporterUserId" ON "SafetyReports" ("ReporterUserId");

CREATE INDEX "IX_SafetyReports_RideSessionId" ON "SafetyReports" ("RideSessionId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261122043124_InitialWaferSchema', '10.0.16');

COMMIT;

BEGIN TRANSACTION;
ALTER TABLE "RideSessions" ADD "BoardingPin" nvarchar(6) NOT NULL DEFAULT '';

ALTER TABLE "RideSessions" ADD "BookingReferenceCode" nvarchar(50) NULL;

ALTER TABLE "RideSessions" ADD "ExactLandmark" nvarchar(150) NULL;

ALTER TABLE "RideSessions" ADD "GenderFilter" nvarchar(30) NULL;

ALTER TABLE "RideSessions" ADD "PartyCode" nvarchar(12) NOT NULL DEFAULT '';

ALTER TABLE "RideSessions" ADD "RequiresHostApproval" bit NOT NULL DEFAULT 0;

ALTER TABLE "RideSessions" ADD "SeaterTier" int NOT NULL DEFAULT 0;

ALTER TABLE "RideSessions" ADD "StudentsOnly" bit NOT NULL DEFAULT 0;

ALTER TABLE "RideSessions" ADD "VerifiedOnly" bit NOT NULL DEFAULT 0;

ALTER TABLE "AspNetUsers" ADD "Age" int NULL;

ALTER TABLE "AspNetUsers" ADD "AvatarUrl" nvarchar(max) NULL;

ALTER TABLE "AspNetUsers" ADD "BirthDate" datetime2 NULL;

ALTER TABLE "AspNetUsers" ADD "Classification" nvarchar(50) NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "EmergencyContactName" nvarchar(100) NULL;

ALTER TABLE "AspNetUsers" ADD "EmergencyContactNumber" nvarchar(100) NULL;

ALTER TABLE "AspNetUsers" ADD "Gender" nvarchar(30) NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "IdNumber" nvarchar(50) NOT NULL DEFAULT '';

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261201140053_Nov28ProfileAndRideFields', '10.0.16');

COMMIT;

BEGIN TRANSACTION;
DROP INDEX "UserNameIndex";

DROP INDEX "RoleNameIndex";

ALTER TABLE "RideSessions" ADD "HostSeat" TEXT NOT NULL DEFAULT '';

ALTER TABLE "RideSessions" ADD "LuggageCount" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "RideSessions" ADD "Notes" TEXT NULL;

ALTER TABLE "MatchParticipants" ADD "ChosenSeat" TEXT NOT NULL DEFAULT '';

ALTER TABLE "MatchParticipants" ADD "PaymentMethod" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "AutoPaySplits" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "AspNetUsers" ADD "Bio" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "DestLat" REAL NOT NULL DEFAULT 0.0;

ALTER TABLE "AspNetUsers" ADD "DestLng" REAL NOT NULL DEFAULT 0.0;

ALTER TABLE "AspNetUsers" ADD "Destination" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "Handle" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "HomeAddress" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "Location" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "Mbti" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "PickupLat" REAL NOT NULL DEFAULT 0.0;

ALTER TABLE "AspNetUsers" ADD "PickupLng" REAL NOT NULL DEFAULT 0.0;

ALTER TABLE "AspNetUsers" ADD "SavedPlaceAddress" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "SearchRadiusKm" REAL NOT NULL DEFAULT 0.0;

ALTER TABLE "AspNetUsers" ADD "WalletBalance" decimal(10,2) NOT NULL DEFAULT '0.0';

ALTER TABLE "AspNetUsers" ADD "WorkAddress" TEXT NOT NULL DEFAULT '';

ALTER TABLE "AspNetUsers" ADD "Zodiac" TEXT NOT NULL DEFAULT '';

CREATE TABLE "UserMoments" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_UserMoments" PRIMARY KEY AUTOINCREMENT,
    "UserId" TEXT NOT NULL,
    "Content" TEXT NOT NULL,
    "AccentEmoji" TEXT NOT NULL,
    "Likes" INTEGER NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    CONSTRAINT "FK_UserMoments_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE "WalletTransactions" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_WalletTransactions" PRIMARY KEY AUTOINCREMENT,
    "UserId" TEXT NOT NULL,
    "Type" TEXT NOT NULL,
    "Title" TEXT NOT NULL,
    "ChannelOrNote" TEXT NOT NULL,
    "ReferenceCode" TEXT NOT NULL,
    "Amount" decimal(10,2) NOT NULL,
    "BalanceAfter" decimal(10,2) NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    CONSTRAINT "FK_WalletTransactions_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX "UserNameIndex" ON "AspNetUsers" ("NormalizedUserName");

CREATE UNIQUE INDEX "RoleNameIndex" ON "AspNetRoles" ("NormalizedName");

CREATE INDEX "IX_UserMoments_UserId" ON "UserMoments" ("UserId");

CREATE INDEX "IX_WalletTransactions_UserId" ON "WalletTransactions" ("UserId");

CREATE TABLE "ef_temp_SafetyReports" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_SafetyReports" PRIMARY KEY AUTOINCREMENT,
    "CreatedAt" TEXT NOT NULL,
    "Description" TEXT NULL,
    "IsResolved" INTEGER NOT NULL,
    "Reason" TEXT NOT NULL,
    "ReportedUserId" TEXT NOT NULL,
    "ReporterUserId" TEXT NOT NULL,
    "RideSessionId" INTEGER NOT NULL,
    CONSTRAINT "FK_SafetyReports_AspNetUsers_ReportedUserId" FOREIGN KEY ("ReportedUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_SafetyReports_AspNetUsers_ReporterUserId" FOREIGN KEY ("ReporterUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_SafetyReports_RideSessions_RideSessionId" FOREIGN KEY ("RideSessionId") REFERENCES "RideSessions" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_SafetyReports" ("Id", "CreatedAt", "Description", "IsResolved", "Reason", "ReportedUserId", "ReporterUserId", "RideSessionId")
SELECT "Id", "CreatedAt", "Description", "IsResolved", "Reason", "ReportedUserId", "ReporterUserId", "RideSessionId"
FROM "SafetyReports";

CREATE TABLE "ef_temp_RideSessions" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_RideSessions" PRIMARY KEY AUTOINCREMENT,
    "BoardingPin" TEXT NOT NULL,
    "BookingReferenceCode" TEXT NULL,
    "CreatedAt" TEXT NOT NULL,
    "DepartureTime" TEXT NOT NULL,
    "DestinationHub" TEXT NOT NULL,
    "DropoffLatitude" REAL NOT NULL,
    "DropoffLongitude" REAL NOT NULL,
    "EstimatedTotalFare" decimal(10,2) NOT NULL,
    "ExactLandmark" TEXT NULL,
    "GenderFilter" TEXT NULL,
    "HostSeat" TEXT NOT NULL,
    "HostUserId" TEXT NOT NULL,
    "LuggageCount" INTEGER NOT NULL,
    "MaxSeats" INTEGER NOT NULL,
    "Notes" TEXT NULL,
    "OriginHub" TEXT NOT NULL,
    "PartyCode" TEXT NOT NULL,
    "PickupLatitude" REAL NOT NULL,
    "PickupLongitude" REAL NOT NULL,
    "RequiresHostApproval" INTEGER NOT NULL,
    "RideProvider" TEXT NOT NULL,
    "SeaterTier" INTEGER NOT NULL,
    "Status" TEXT NOT NULL,
    "StudentsOnly" INTEGER NOT NULL,
    "VerifiedOnly" INTEGER NOT NULL,
    CONSTRAINT "FK_RideSessions_AspNetUsers_HostUserId" FOREIGN KEY ("HostUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
);

INSERT INTO "ef_temp_RideSessions" ("Id", "BoardingPin", "BookingReferenceCode", "CreatedAt", "DepartureTime", "DestinationHub", "DropoffLatitude", "DropoffLongitude", "EstimatedTotalFare", "ExactLandmark", "GenderFilter", "HostSeat", "HostUserId", "LuggageCount", "MaxSeats", "Notes", "OriginHub", "PartyCode", "PickupLatitude", "PickupLongitude", "RequiresHostApproval", "RideProvider", "SeaterTier", "Status", "StudentsOnly", "VerifiedOnly")
SELECT "Id", "BoardingPin", "BookingReferenceCode", "CreatedAt", "DepartureTime", "DestinationHub", "DropoffLatitude", "DropoffLongitude", "EstimatedTotalFare", "ExactLandmark", "GenderFilter", "HostSeat", "HostUserId", "LuggageCount", "MaxSeats", "Notes", "OriginHub", "PartyCode", "PickupLatitude", "PickupLongitude", "RequiresHostApproval", "RideProvider", "SeaterTier", "Status", "StudentsOnly", "VerifiedOnly"
FROM "RideSessions";

CREATE TABLE "ef_temp_MatchParticipants" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_MatchParticipants" PRIMARY KEY AUTOINCREMENT,
    "ChosenSeat" TEXT NOT NULL,
    "CurrentCrumbLat" REAL NULL,
    "CurrentCrumbLng" REAL NULL,
    "JoinedAt" TEXT NOT NULL,
    "PassengerUserId" TEXT NOT NULL,
    "PaymentMethod" TEXT NOT NULL,
    "RideSessionId" INTEGER NOT NULL,
    "SplitAmount" decimal(10,2) NOT NULL,
    "Status" TEXT NOT NULL,
    CONSTRAINT "FK_MatchParticipants_AspNetUsers_PassengerUserId" FOREIGN KEY ("PassengerUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_MatchParticipants_RideSessions_RideSessionId" FOREIGN KEY ("RideSessionId") REFERENCES "RideSessions" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_MatchParticipants" ("Id", "ChosenSeat", "CurrentCrumbLat", "CurrentCrumbLng", "JoinedAt", "PassengerUserId", "PaymentMethod", "RideSessionId", "SplitAmount", "Status")
SELECT "Id", "ChosenSeat", "CurrentCrumbLat", "CurrentCrumbLng", "JoinedAt", "PassengerUserId", "PaymentMethod", "RideSessionId", "SplitAmount", "Status"
FROM "MatchParticipants";

CREATE TABLE "ef_temp_ChatMessages" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_ChatMessages" PRIMARY KEY AUTOINCREMENT,
    "Content" TEXT NOT NULL,
    "RideSessionId" INTEGER NOT NULL,
    "SenderUserId" TEXT NOT NULL,
    "SentAt" TEXT NOT NULL,
    CONSTRAINT "FK_ChatMessages_AspNetUsers_SenderUserId" FOREIGN KEY ("SenderUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_ChatMessages_RideSessions_RideSessionId" FOREIGN KEY ("RideSessionId") REFERENCES "RideSessions" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_ChatMessages" ("Id", "Content", "RideSessionId", "SenderUserId", "SentAt")
SELECT "Id", "Content", "RideSessionId", "SenderUserId", "SentAt"
FROM "ChatMessages";

CREATE TABLE "ef_temp_AspNetUserTokens" (
    "UserId" TEXT NOT NULL,
    "LoginProvider" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Value" TEXT NULL,
    CONSTRAINT "PK_AspNetUserTokens" PRIMARY KEY ("UserId", "LoginProvider", "Name"),
    CONSTRAINT "FK_AspNetUserTokens_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_AspNetUserTokens" ("UserId", "LoginProvider", "Name", "Value")
SELECT "UserId", "LoginProvider", "Name", "Value"
FROM "AspNetUserTokens";

CREATE TABLE "ef_temp_AspNetUsers" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_AspNetUsers" PRIMARY KEY,
    "AccessFailedCount" INTEGER NOT NULL,
    "Age" INTEGER NULL,
    "AutoPaySplits" INTEGER NOT NULL,
    "AvatarUrl" TEXT NULL,
    "Bio" TEXT NOT NULL,
    "BirthDate" TEXT NULL,
    "Classification" TEXT NOT NULL,
    "CommuterType" TEXT NOT NULL,
    "ConcurrencyStamp" TEXT NULL,
    "CreatedAt" TEXT NOT NULL,
    "DestLat" REAL NOT NULL,
    "DestLng" REAL NOT NULL,
    "Destination" TEXT NOT NULL,
    "Email" TEXT NULL,
    "EmailConfirmed" INTEGER NOT NULL,
    "EmergencyContactName" TEXT NULL,
    "EmergencyContactNumber" TEXT NULL,
    "FullName" TEXT NOT NULL,
    "Gender" TEXT NOT NULL,
    "Handle" TEXT NOT NULL,
    "HomeAddress" TEXT NOT NULL,
    "IdCardImagePath" TEXT NULL,
    "IdNumber" TEXT NOT NULL,
    "Location" TEXT NOT NULL,
    "LockoutEnabled" INTEGER NOT NULL,
    "LockoutEnd" TEXT NULL,
    "Mbti" TEXT NOT NULL,
    "NormalizedEmail" TEXT NULL,
    "NormalizedUserName" TEXT NULL,
    "PasswordHash" TEXT NULL,
    "PhoneNumber" TEXT NULL,
    "PhoneNumberConfirmed" INTEGER NOT NULL,
    "PickupLat" REAL NOT NULL,
    "PickupLng" REAL NOT NULL,
    "SavedPlaceAddress" TEXT NOT NULL,
    "SchoolOrCompany" TEXT NOT NULL,
    "SearchRadiusKm" REAL NOT NULL,
    "SecurityStamp" TEXT NULL,
    "TrustRating" REAL NOT NULL,
    "TwoFactorEnabled" INTEGER NOT NULL,
    "UserName" TEXT NULL,
    "VerificationStatus" TEXT NOT NULL,
    "WalletBalance" decimal(10,2) NOT NULL,
    "WorkAddress" TEXT NOT NULL,
    "Zodiac" TEXT NOT NULL
);

INSERT INTO "ef_temp_AspNetUsers" ("Id", "AccessFailedCount", "Age", "AutoPaySplits", "AvatarUrl", "Bio", "BirthDate", "Classification", "CommuterType", "ConcurrencyStamp", "CreatedAt", "DestLat", "DestLng", "Destination", "Email", "EmailConfirmed", "EmergencyContactName", "EmergencyContactNumber", "FullName", "Gender", "Handle", "HomeAddress", "IdCardImagePath", "IdNumber", "Location", "LockoutEnabled", "LockoutEnd", "Mbti", "NormalizedEmail", "NormalizedUserName", "PasswordHash", "PhoneNumber", "PhoneNumberConfirmed", "PickupLat", "PickupLng", "SavedPlaceAddress", "SchoolOrCompany", "SearchRadiusKm", "SecurityStamp", "TrustRating", "TwoFactorEnabled", "UserName", "VerificationStatus", "WalletBalance", "WorkAddress", "Zodiac")
SELECT "Id", "AccessFailedCount", "Age", "AutoPaySplits", "AvatarUrl", "Bio", "BirthDate", "Classification", "CommuterType", "ConcurrencyStamp", "CreatedAt", "DestLat", "DestLng", "Destination", "Email", "EmailConfirmed", "EmergencyContactName", "EmergencyContactNumber", "FullName", "Gender", "Handle", "HomeAddress", "IdCardImagePath", "IdNumber", "Location", "LockoutEnabled", "LockoutEnd", "Mbti", "NormalizedEmail", "NormalizedUserName", "PasswordHash", "PhoneNumber", "PhoneNumberConfirmed", "PickupLat", "PickupLng", "SavedPlaceAddress", "SchoolOrCompany", "SearchRadiusKm", "SecurityStamp", "TrustRating", "TwoFactorEnabled", "UserName", "VerificationStatus", "WalletBalance", "WorkAddress", "Zodiac"
FROM "AspNetUsers";

CREATE TABLE "ef_temp_AspNetUserRoles" (
    "UserId" TEXT NOT NULL,
    "RoleId" TEXT NOT NULL,
    CONSTRAINT "PK_AspNetUserRoles" PRIMARY KEY ("UserId", "RoleId"),
    CONSTRAINT "FK_AspNetUserRoles_AspNetRoles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "AspNetRoles" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_AspNetUserRoles_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_AspNetUserRoles" ("UserId", "RoleId")
SELECT "UserId", "RoleId"
FROM "AspNetUserRoles";

CREATE TABLE "ef_temp_AspNetUserLogins" (
    "LoginProvider" TEXT NOT NULL,
    "ProviderKey" TEXT NOT NULL,
    "ProviderDisplayName" TEXT NULL,
    "UserId" TEXT NOT NULL,
    CONSTRAINT "PK_AspNetUserLogins" PRIMARY KEY ("LoginProvider", "ProviderKey"),
    CONSTRAINT "FK_AspNetUserLogins_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_AspNetUserLogins" ("LoginProvider", "ProviderKey", "ProviderDisplayName", "UserId")
SELECT "LoginProvider", "ProviderKey", "ProviderDisplayName", "UserId"
FROM "AspNetUserLogins";

CREATE TABLE "ef_temp_AspNetUserClaims" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AspNetUserClaims" PRIMARY KEY AUTOINCREMENT,
    "ClaimType" TEXT NULL,
    "ClaimValue" TEXT NULL,
    "UserId" TEXT NOT NULL,
    CONSTRAINT "FK_AspNetUserClaims_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_AspNetUserClaims" ("Id", "ClaimType", "ClaimValue", "UserId")
SELECT "Id", "ClaimType", "ClaimValue", "UserId"
FROM "AspNetUserClaims";

CREATE TABLE "ef_temp_AspNetRoles" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_AspNetRoles" PRIMARY KEY,
    "ConcurrencyStamp" TEXT NULL,
    "Name" TEXT NULL,
    "NormalizedName" TEXT NULL
);

INSERT INTO "ef_temp_AspNetRoles" ("Id", "ConcurrencyStamp", "Name", "NormalizedName")
SELECT "Id", "ConcurrencyStamp", "Name", "NormalizedName"
FROM "AspNetRoles";

CREATE TABLE "ef_temp_AspNetRoleClaims" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AspNetRoleClaims" PRIMARY KEY AUTOINCREMENT,
    "ClaimType" TEXT NULL,
    "ClaimValue" TEXT NULL,
    "RoleId" TEXT NOT NULL,
    CONSTRAINT "FK_AspNetRoleClaims_AspNetRoles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "AspNetRoles" ("Id") ON DELETE CASCADE
);

INSERT INTO "ef_temp_AspNetRoleClaims" ("Id", "ClaimType", "ClaimValue", "RoleId")
SELECT "Id", "ClaimType", "ClaimValue", "RoleId"
FROM "AspNetRoleClaims";

COMMIT;

PRAGMA foreign_keys = 0;

BEGIN TRANSACTION;
DROP TABLE "SafetyReports";

ALTER TABLE "ef_temp_SafetyReports" RENAME TO "SafetyReports";

DROP TABLE "RideSessions";

ALTER TABLE "ef_temp_RideSessions" RENAME TO "RideSessions";

DROP TABLE "MatchParticipants";

ALTER TABLE "ef_temp_MatchParticipants" RENAME TO "MatchParticipants";

DROP TABLE "ChatMessages";

ALTER TABLE "ef_temp_ChatMessages" RENAME TO "ChatMessages";

DROP TABLE "AspNetUserTokens";

ALTER TABLE "ef_temp_AspNetUserTokens" RENAME TO "AspNetUserTokens";

DROP TABLE "AspNetUsers";

ALTER TABLE "ef_temp_AspNetUsers" RENAME TO "AspNetUsers";

DROP TABLE "AspNetUserRoles";

ALTER TABLE "ef_temp_AspNetUserRoles" RENAME TO "AspNetUserRoles";

DROP TABLE "AspNetUserLogins";

ALTER TABLE "ef_temp_AspNetUserLogins" RENAME TO "AspNetUserLogins";

DROP TABLE "AspNetUserClaims";

ALTER TABLE "ef_temp_AspNetUserClaims" RENAME TO "AspNetUserClaims";

DROP TABLE "AspNetRoles";

ALTER TABLE "ef_temp_AspNetRoles" RENAME TO "AspNetRoles";

DROP TABLE "AspNetRoleClaims";

ALTER TABLE "ef_temp_AspNetRoleClaims" RENAME TO "AspNetRoleClaims";

COMMIT;

PRAGMA foreign_keys = 1;

BEGIN TRANSACTION;
CREATE INDEX "IX_SafetyReports_ReportedUserId" ON "SafetyReports" ("ReportedUserId");

CREATE INDEX "IX_SafetyReports_ReporterUserId" ON "SafetyReports" ("ReporterUserId");

CREATE INDEX "IX_SafetyReports_RideSessionId" ON "SafetyReports" ("RideSessionId");

CREATE INDEX "IX_RideSessions_HostUserId" ON "RideSessions" ("HostUserId");

CREATE INDEX "IX_MatchParticipants_PassengerUserId" ON "MatchParticipants" ("PassengerUserId");

CREATE INDEX "IX_MatchParticipants_RideSessionId" ON "MatchParticipants" ("RideSessionId");

CREATE INDEX "IX_ChatMessages_RideSessionId" ON "ChatMessages" ("RideSessionId");

CREATE INDEX "IX_ChatMessages_SenderUserId" ON "ChatMessages" ("SenderUserId");

CREATE INDEX "EmailIndex" ON "AspNetUsers" ("NormalizedEmail");

CREATE UNIQUE INDEX "UserNameIndex" ON "AspNetUsers" ("NormalizedUserName");

CREATE INDEX "IX_AspNetUserRoles_RoleId" ON "AspNetUserRoles" ("RoleId");

CREATE INDEX "IX_AspNetUserLogins_UserId" ON "AspNetUserLogins" ("UserId");

CREATE INDEX "IX_AspNetUserClaims_UserId" ON "AspNetUserClaims" ("UserId");

CREATE UNIQUE INDEX "RoleNameIndex" ON "AspNetRoles" ("NormalizedName");

CREATE INDEX "IX_AspNetRoleClaims_RoleId" ON "AspNetRoleClaims" ("RoleId");

COMMIT;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261212050056_SyncApplicationUserSchema', '10.0.16');

