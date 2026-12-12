
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Hubs;
using Wafer.Models;
using Wafer.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;

var useSqlite = builder.Configuration.GetValue<bool>("ConnectionStrings:UseSqlite") ||
                builder.Configuration.GetValue<bool>("UseSqlite") ||
                string.IsNullOrWhiteSpace(connectionString) ||
                connectionString.Contains("wafergroup1.database.windows.net.database.windows.net", StringComparison.OrdinalIgnoreCase) ||
                connectionString.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (useSqlite)
    {
        var sqliteConn = builder.Configuration.GetConnectionString("SqliteConnection")
                         ?? builder.Configuration["SqliteConnection"]
                         ?? "Data Source=app.db";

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
builder.Services.AddSignalR();
builder.Services.AddSingleton<WaferAppState>();
builder.Services.AddSingleton<OtpService>();

var keysDir = new DirectoryInfo(
    Path.Combine(Path.GetTempPath(), "WayferDataProtectionKeys"));

keysDir.Create();

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(keysDir);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
});

var app = builder.Build();

// Apply EF Core migrations instead of using EnsureCreated/EnsureDeleted.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    await db.Database.MigrateAsync();

    if (useSqlite)
    {
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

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

        foreach (var user in seedUsers)
        {
            if (await userManager.FindByEmailAsync(user.Email!) == null)
            {
                var result = await userManager.CreateAsync(user, "Wayfer123");

                if (!result.Succeeded)
                {
                    var errors = string.Join(
                        "; ",
                        result.Errors.Select(error => error.Description));

                    throw new Exception(
                        $"Failed to seed user {user.Email}: {errors}");
                }
            }
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHub<RideHub>("/ridehub");

app.Run();
