using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Hubs;
using Wafer.Models;
using Wafer.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Secrets.json", optional: true, reloadOnChange: true);
builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;
var useSqlite = builder.Configuration.GetValue<bool>("ConnectionStrings:UseSqlite") ||
                string.IsNullOrWhiteSpace(connectionString) ||
                connectionString.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (useSqlite)
    {
        var sqliteConn = builder.Configuration.GetConnectionString("SqliteConnection") ?? "Data Source=app.db";
        if (sqliteConn.Equals("Data Source=app.db", StringComparison.OrdinalIgnoreCase))
        {
            sqliteConn = $"Data Source={Path.Combine(builder.Environment.ContentRootPath, "app.db")}";
        }
        options.UseSqlite(sqliteConn);
    }
    else
    {
        options.UseSqlServer(
            connectionString,
            sqlServerOptions => sqlServerOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(10),
                errorNumbersToAdd: null));
    }
});

builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient<ZoomCallService>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<WaferAppState>();
builder.Services.AddSingleton<OtpService>();
builder.Services.AddSingleton<EmailService>();
builder.Services.AddSingleton<GoogleMapsService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHostedService<InactivityCleanupService>();

var keysDir = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "WayferDataProtectionKeys"));
keysDir.Create();
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(keysDir);

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.ExpireTimeSpan = TimeSpan.FromMinutes(15);
    o.SlidingExpiration = true;
});

var app = builder.Build();

if (useSqlite)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // Ensure SQLite database and tables exist without wiping existing user accounts
    db.Database.EnsureCreated();

    // Safely add new columns to existing SQLite databases without wiping data
    var conn = db.Database.GetDbConnection();
    await conn.OpenAsync();
    var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    await using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = "PRAGMA table_info('AspNetUsers');";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            existingCols.Add(reader.GetString(1));
    }
    if (!existingCols.Contains("ReviewCount"))
    {
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN ReviewCount INTEGER NOT NULL DEFAULT 0;");
    }
    if (!existingCols.Contains("GenderPreference"))
    {
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN GenderPreference TEXT NOT NULL DEFAULT 'Anyone';");
    }
    if (!existingCols.Contains("TermsAcceptedAt"))
    {
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN TermsAcceptedAt TEXT NULL;");
    }
    if (!existingCols.Contains("LastSeenUtc"))
    {
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN LastSeenUtc TEXT NULL;");
    }

    var rideCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    await using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = "PRAGMA table_info('RideSessions');";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rideCols.Add(reader.GetString(1));
    }
    if (!rideCols.Contains("BookingUrgency"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE RideSessions ADD COLUMN BookingUrgency TEXT NOT NULL DEFAULT 'Urgent';");
    if (!rideCols.Contains("HostBooked"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE RideSessions ADD COLUMN HostBooked INTEGER NOT NULL DEFAULT 0;");
    if (!rideCols.Contains("HostBookedAt"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE RideSessions ADD COLUMN HostBookedAt TEXT NULL;");
    if (!rideCols.Contains("HostBoarded"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE RideSessions ADD COLUMN HostBoarded INTEGER NOT NULL DEFAULT 0;");
    if (!rideCols.Contains("HostBoardedAt"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE RideSessions ADD COLUMN HostBoardedAt TEXT NULL;");

    var partCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    await using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = "PRAGMA table_info('MatchParticipants');";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            partCols.Add(reader.GetString(1));
    }
    if (!partCols.Contains("HasBooked"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE MatchParticipants ADD COLUMN HasBooked INTEGER NOT NULL DEFAULT 0;");
    if (!partCols.Contains("BookedAt"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE MatchParticipants ADD COLUMN BookedAt TEXT NULL;");
    if (!partCols.Contains("HasBoarded"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE MatchParticipants ADD COLUMN HasBoarded INTEGER NOT NULL DEFAULT 0;");
    if (!partCols.Contains("BoardedAt"))
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE MatchParticipants ADD COLUMN BoardedAt TEXT NULL;");

    // Ensure UserMoments.Shares, MomentComments, and DirectMessages exist in SQLite
    var momentCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    await using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = "PRAGMA table_info('UserMoments');";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            momentCols.Add(reader.GetString(1));
    }
    if (!momentCols.Contains("Shares"))
    {
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE UserMoments ADD COLUMN Shares INTEGER NOT NULL DEFAULT 0;");
    }

    await db.Database.ExecuteSqlRawAsync(@"
        CREATE TABLE IF NOT EXISTS DirectMessages (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            SenderUserId TEXT NOT NULL,
            RecipientUserId TEXT NOT NULL,
            Content TEXT NOT NULL,
            AttachmentUrl TEXT NULL,
            AttachmentType TEXT NULL,
            AttachmentName TEXT NULL,
            IsUnsent INTEGER NOT NULL DEFAULT 0,
            ReplyToMessageId INTEGER NULL,
            ReplyToSenderName TEXT NULL,
            ReplyToPreview TEXT NULL,
            ReactionsJson TEXT NULL,
            SentAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS MomentComments (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            UserMomentId INTEGER NOT NULL,
            UserId TEXT NOT NULL,
            Content TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            FOREIGN KEY (UserMomentId) REFERENCES UserMoments(Id) ON DELETE CASCADE
        );
        CREATE TABLE IF NOT EXISTS ThreadReadReceipts (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            ThreadKey TEXT NOT NULL,
            UserId TEXT NOT NULL,
            LastReadMessageId INTEGER NOT NULL,
            ReadAt TEXT NOT NULL
        );
    ");

    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var seedUsers = new[]
    {
        new ApplicationUser
        {
            UserName = "prince@wayfer.local",
            Email = "prince@wayfer.local",
            EmailConfirmed = true,
            FullName = "Prince Lee",
            PhoneNumber = "09171234567",
            PhoneNumberConfirmed = true,
            SchoolOrCompany = "Polytechnic University of the Philippines",
            CommuterType = "Student",
            Gender = "Male",
            Age = 21,
            Classification = "Student",
            IdNumber = "2023-00412-MN-0",
            VerificationStatus = "Verified",
            TrustRating = 9.4,
            WalletBalance = 1000m,
            Handle = "@adx.znz__",
            Bio = "",
            Mbti = "ENFP",
            Zodiac = "Gemini",
            Location = "Anonas St, Sta. Mesa, Manila"
        },
        new ApplicationUser
        {
            UserName = "cathy@wayfer.local",
            Email = "cathy@wayfer.local",
            EmailConfirmed = true,
            FullName = "Cathy Fukiko",
            PhoneNumber = "09172223344",
            PhoneNumberConfirmed = true,
            SchoolOrCompany = "Far Eastern University",
            CommuterType = "Student",
            Gender = "Female",
            Age = 21,
            Classification = "Student",
            IdNumber = "2022-01884-FEU",
            VerificationStatus = "Verified",
            TrustRating = 9.2,
            WalletBalance = 1000m,
            Handle = "@cathyfukiko",
            Bio = "",
            Mbti = "INFJ",
            Zodiac = "Virgo",
            Location = "Sampaloc, Manila"
        },
        new ApplicationUser
        {
            UserName = "malou@wayfer.local",
            Email = "malou@wayfer.local",
            EmailConfirmed = true,
            FullName = "Malou Wang",
            PhoneNumber = "09173334455",
            PhoneNumberConfirmed = true,
            SchoolOrCompany = "Polytechnic University of the Philippines",
            CommuterType = "Student",
            Gender = "Female",
            Age = 22,
            Classification = "Student",
            IdNumber = "2022-00912-MN-0",
            VerificationStatus = "Verified",
            TrustRating = 8.8,
            WalletBalance = 1000m,
            Handle = "@malouwang",
            Bio = "",
            Mbti = "ISTJ",
            Zodiac = "Capricorn",
            Location = "Pureza, Manila"
        },
        new ApplicationUser
        {
            UserName = "tina@wayfer.local",
            Email = "tina@wayfer.local",
            EmailConfirmed = true,
            FullName = "Tina Moorean",
            PhoneNumber = "09174445566",
            PhoneNumberConfirmed = true,
            SchoolOrCompany = "University of the East",
            CommuterType = "Student",
            Gender = "Female",
            Age = 20,
            Classification = "Student",
            IdNumber = "2024-04511-UE",
            VerificationStatus = "Verified",
            TrustRating = 8.5,
            WalletBalance = 1000m,
            Handle = "@tinamoorean",
            Bio = "",
            Mbti = "ENTP",
            Zodiac = "Aquarius",
            Location = "Teresa St, Sta. Mesa"
        }
    };

    foreach (var su in seedUsers)
    {
        if (await userManager.FindByEmailAsync(su.Email!) == null)
        {
            await userManager.CreateAsync(su, "Wayfer123");
        }
    }
}
else
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.ExecuteSqlRawAsync(@"
        IF COL_LENGTH(N'dbo.AspNetUsers', N'ReviewCount') IS NULL
            ALTER TABLE [dbo].[AspNetUsers] ADD [ReviewCount] int NOT NULL CONSTRAINT [DF_AspNetUsers_ReviewCount] DEFAULT 0;
        IF COL_LENGTH(N'dbo.AspNetUsers', N'GenderPreference') IS NULL
            ALTER TABLE [dbo].[AspNetUsers] ADD [GenderPreference] nvarchar(40) NOT NULL CONSTRAINT [DF_AspNetUsers_GenderPreference] DEFAULT N'Anyone';
        IF COL_LENGTH(N'dbo.AspNetUsers', N'TermsAcceptedAt') IS NULL
            ALTER TABLE [dbo].[AspNetUsers] ADD [TermsAcceptedAt] datetime2 NULL;
IF COL_LENGTH(N'dbo.AspNetUsers', N'LastSeenUtc') IS NULL
ALTER TABLE [dbo].[AspNetUsers] ADD [LastSeenUtc] datetime2 NULL;
        IF COLUMNPROPERTY(OBJECT_ID(N'dbo.AspNetUsers'), N'SchoolOrCompany', 'AllowsNull') = 0
            ALTER TABLE [dbo].[AspNetUsers] ALTER COLUMN [SchoolOrCompany] nvarchar(120) NULL;
        IF COLUMNPROPERTY(OBJECT_ID(N'dbo.AspNetUsers'), N'IdNumber', 'AllowsNull') = 0
            ALTER TABLE [dbo].[AspNetUsers] ALTER COLUMN [IdNumber] nvarchar(50) NULL;

        IF COL_LENGTH(N'dbo.RideSessions', N'BookingUrgency') IS NULL
            ALTER TABLE [dbo].[RideSessions] ADD [BookingUrgency] nvarchar(20) NOT NULL CONSTRAINT [DF_RideSessions_BookingUrgency] DEFAULT N'Urgent';
        IF COL_LENGTH(N'dbo.RideSessions', N'Status') IS NOT NULL AND COL_LENGTH(N'dbo.RideSessions', N'Status') < 60
            ALTER TABLE [dbo].[RideSessions] ALTER COLUMN [Status] nvarchar(30) NOT NULL;
        IF COL_LENGTH(N'dbo.RideSessions', N'HostBooked') IS NULL
            ALTER TABLE [dbo].[RideSessions] ADD [HostBooked] bit NOT NULL CONSTRAINT [DF_RideSessions_HostBooked] DEFAULT 0;
        IF COL_LENGTH(N'dbo.RideSessions', N'HostBookedAt') IS NULL
            ALTER TABLE [dbo].[RideSessions] ADD [HostBookedAt] datetime2 NULL;
        IF COL_LENGTH(N'dbo.RideSessions', N'HostBoarded') IS NULL
            ALTER TABLE [dbo].[RideSessions] ADD [HostBoarded] bit NOT NULL CONSTRAINT [DF_RideSessions_HostBoarded] DEFAULT 0;
        IF COL_LENGTH(N'dbo.RideSessions', N'HostBoardedAt') IS NULL
            ALTER TABLE [dbo].[RideSessions] ADD [HostBoardedAt] datetime2 NULL;

        IF COL_LENGTH(N'dbo.MatchParticipants', N'HasBooked') IS NULL
            ALTER TABLE [dbo].[MatchParticipants] ADD [HasBooked] bit NOT NULL CONSTRAINT [DF_MatchParticipants_HasBooked] DEFAULT 0;
        IF COL_LENGTH(N'dbo.MatchParticipants', N'BookedAt') IS NULL
            ALTER TABLE [dbo].[MatchParticipants] ADD [BookedAt] datetime2 NULL;
        IF COL_LENGTH(N'dbo.MatchParticipants', N'HasBoarded') IS NULL
            ALTER TABLE [dbo].[MatchParticipants] ADD [HasBoarded] bit NOT NULL CONSTRAINT [DF_MatchParticipants_HasBoarded] DEFAULT 0;
        IF COL_LENGTH(N'dbo.MatchParticipants', N'BoardedAt') IS NULL
            ALTER TABLE [dbo].[MatchParticipants] ADD [BoardedAt] datetime2 NULL;

        IF COL_LENGTH(N'dbo.UserMoments', N'ImageUrl') IS NULL
            ALTER TABLE [dbo].[UserMoments] ADD [ImageUrl] nvarchar(300) NULL;
        IF COL_LENGTH(N'dbo.UserMoments', N'Shares') IS NULL
            ALTER TABLE [dbo].[UserMoments] ADD [Shares] int NOT NULL CONSTRAINT [DF_UserMoments_Shares] DEFAULT 0;

        IF OBJECT_ID(N'dbo.DirectMessages', N'U') IS NULL
        CREATE TABLE [dbo].[DirectMessages] (
            [Id] int NOT NULL IDENTITY(1,1) PRIMARY KEY,
            [SenderUserId] nvarchar(450) NOT NULL,
            [RecipientUserId] nvarchar(450) NOT NULL,
            [Content] nvarchar(1000) NOT NULL,
            [AttachmentUrl] nvarchar(300) NULL,
            [AttachmentType] nvarchar(20) NULL,
            [AttachmentName] nvarchar(150) NULL,
            [IsUnsent] bit NOT NULL DEFAULT 0,
            [ReplyToMessageId] int NULL,
            [ReplyToSenderName] nvarchar(100) NULL,
            [ReplyToPreview] nvarchar(200) NULL,
            [ReactionsJson] nvarchar(2000) NULL,
            [SentAt] datetime2 NOT NULL
        );
        IF OBJECT_ID(N'dbo.MomentComments', N'U') IS NULL
        CREATE TABLE [dbo].[MomentComments] (
            [Id] int NOT NULL IDENTITY(1,1) PRIMARY KEY,
            [UserMomentId] int NOT NULL,
            [UserId] nvarchar(450) NOT NULL,
            [Content] nvarchar(400) NOT NULL,
            [CreatedAt] datetime2 NOT NULL
        );
        IF OBJECT_ID(N'dbo.ThreadReadReceipts', N'U') IS NULL
        CREATE TABLE [dbo].[ThreadReadReceipts] (
            [Id] int NOT NULL IDENTITY(1,1) PRIMARY KEY,
            [ThreadKey] nvarchar(120) NOT NULL,
            [UserId] nvarchar(450) NOT NULL,
            [LastReadMessageId] int NOT NULL,
            [ReadAt] datetime2 NOT NULL
        );

        IF COL_LENGTH(N'dbo.ChatMessages', N'AttachmentUrl') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [AttachmentUrl] nvarchar(300) NULL;
        IF COL_LENGTH(N'dbo.ChatMessages', N'AttachmentType') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [AttachmentType] nvarchar(20) NULL;
        IF COL_LENGTH(N'dbo.ChatMessages', N'AttachmentName') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [AttachmentName] nvarchar(150) NULL;
        IF COL_LENGTH(N'dbo.ChatMessages', N'IsSystem') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [IsSystem] bit NOT NULL CONSTRAINT [DF_ChatMessages_IsSystem] DEFAULT 0;
        IF COL_LENGTH(N'dbo.ChatMessages', N'IsUnsent') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [IsUnsent] bit NOT NULL CONSTRAINT [DF_ChatMessages_IsUnsent] DEFAULT 0;
        IF COL_LENGTH(N'dbo.ChatMessages', N'ReplyToMessageId') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [ReplyToMessageId] int NULL;
        IF COL_LENGTH(N'dbo.ChatMessages', N'ReplyToSenderName') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [ReplyToSenderName] nvarchar(100) NULL;
        IF COL_LENGTH(N'dbo.ChatMessages', N'ReplyToPreview') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [ReplyToPreview] nvarchar(200) NULL;
        IF COL_LENGTH(N'dbo.ChatMessages', N'ReactionsJson') IS NULL
            ALTER TABLE [dbo].[ChatMessages] ADD [ReactionsJson] nvarchar(2000) NULL;

        IF COL_LENGTH(N'dbo.WalletTransactions', N'Title') IS NOT NULL AND COL_LENGTH(N'dbo.WalletTransactions', N'Title') < 600
            ALTER TABLE [dbo].[WalletTransactions] ALTER COLUMN [Title] nvarchar(300) NOT NULL;
        IF COL_LENGTH(N'dbo.WalletTransactions', N'ChannelOrNote') IS NOT NULL AND COL_LENGTH(N'dbo.WalletTransactions', N'ChannelOrNote') < 320
            ALTER TABLE [dbo].[WalletTransactions] ALTER COLUMN [ChannelOrNote] nvarchar(160) NOT NULL;

        IF OBJECT_ID(N'[dbo].[ChatKickVotes]', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[ChatKickVotes] (
                [Id] int NOT NULL IDENTITY(1,1),
                [RideSessionId] int NOT NULL,
                [TargetUserId] nvarchar(max) NOT NULL,
                [VoterUserId] nvarchar(max) NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_ChatKickVotes] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_ChatKickVotes_RideSessions_RideSessionId] FOREIGN KEY ([RideSessionId]) REFERENCES [dbo].[RideSessions] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_ChatKickVotes_RideSessionId] ON [dbo].[ChatKickVotes] ([RideSessionId]);
        END
    ");
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, max-age=0";
    ctx.Response.Headers["Pragma"] = "no-cache";
    ctx.Response.Headers["Expires"] = "0";
    await next();
});

app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true && !ctx.Request.Path.StartsWithSegments("/ridehub"))
    {
        var uid = ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrEmpty(uid)) PresenceTracker.Touch(uid, ctx.RequestServices);
    }
    await next();
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapGet("/api/presence/ping", () => Results.NoContent()).RequireAuthorization();
app.MapHub<RideHub>("/ridehub");

app.Run();
