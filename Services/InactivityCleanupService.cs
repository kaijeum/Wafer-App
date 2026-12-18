using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Hubs;
using Wafer.Models;

namespace Wafer.Services;

/// <summary>Throttled "last seen" tracker fed by authenticated requests and the client heartbeat.</summary>
public static class PresenceTracker
{
    private static readonly ConcurrentDictionary<string, DateTime> LastWrite = new();

    public static void Touch(string userId, IServiceProvider services)
    {
        var now = DateTime.UtcNow;
        if (LastWrite.TryGetValue(userId, out var last) && (now - last).TotalSeconds < 45) return;
        LastWrite[userId] = now;
        var factory = services.GetRequiredService<IServiceScopeFactory>();
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = factory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.Users.Where(u => u.Id == userId)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenUtc, now));
            }
            catch { /* presence is best-effort */ }
        });
    }
}

/// <summary>
/// Every minute: users inactive for 10+ minutes are removed from ride groups they joined,
/// and parties whose host has been inactive for 10+ minutes are cancelled.
/// Rides already boarded or completed are never touched.
/// </summary>
public class InactivityCleanupService : BackgroundService
{
    public static readonly TimeSpan InactivityLimit = TimeSpan.FromMinutes(10);
    private readonly IServiceScopeFactory _scopes;
    private readonly IHubContext<RideHub> _hub;
    private readonly ILogger<InactivityCleanupService> _log;

    public InactivityCleanupService(IServiceScopeFactory scopes, IHubContext<RideHub> hub, ILogger<InactivityCleanupService> log)
    {
        _scopes = scopes;
        _hub = hub;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) { _log.LogWarning(ex, "Inactivity cleanup failed."); }
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cutoff = DateTime.UtcNow - InactivityLimit;

        var inactiveIds = await db.Users
            .Where(u => u.LastSeenUtc != null && u.LastSeenUtc < cutoff)
            .Select(u => u.Id)
            .ToListAsync(ct);
        if (inactiveIds.Count == 0) return;

        var live = new[] { "Open", "Matched", "BookingConfirmed" };
        var sessions = await db.RideSessions
            .Include(r => r.Participants)
            .Where(r => live.Contains(r.Status) &&
                        (inactiveIds.Contains(r.HostUserId) ||
                         r.Participants.Any(p => inactiveIds.Contains(p.PassengerUserId))))
            .ToListAsync(ct);

        var names = await db.Users.Where(u => inactiveIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var cancelled = new List<int>();
        var changed = new List<int>();

        foreach (var s in sessions)
        {
            if (inactiveIds.Contains(s.HostUserId))
            {
                s.Status = "Cancelled";
                foreach (var p in s.Participants.Where(p => p.Status == "Pending")) p.Status = "Rejected";
                db.ChatMessages.Add(new ChatMessage
                {
                    RideSessionId = s.Id,
                    SenderUserId = s.HostUserId,
                    IsSystem = true,
                    Content = $"{names.GetValueOrDefault(s.HostUserId, "The host")} was inactive for 10 minutes. Party cancelled."
                });
                cancelled.Add(s.Id);
                continue;
            }

            var gone = s.Participants.Where(p => p.Status != "Rejected" && inactiveIds.Contains(p.PassengerUserId)).ToList();
            foreach (var p in gone)
            {
                var tag = $"Code {s.PartyCode}";
                var user = await db.Users.FirstOrDefaultAsync(u => u.Id == p.PassengerUserId, ct);
                if (user != null && string.Equals(p.PaymentMethod, "Wallet", StringComparison.OrdinalIgnoreCase) && p.SplitAmount > 0)
                {
                    var deducted = await db.WalletTransactions.AnyAsync(t => t.UserId == user.Id && t.Type == "RideSplit" && t.ChannelOrNote.Contains(tag), ct);
                    var refunded = await db.WalletTransactions.AnyAsync(t => t.UserId == user.Id && t.Title == "Ride Split Refund" && t.ChannelOrNote == $"Left Party #{s.Id}", ct);
                    if (deducted && !refunded)
                    {
                        user.WalletBalance += p.SplitAmount;
                        db.WalletTransactions.Add(new WalletTransaction
                        {
                            UserId = user.Id,
                            Type = "TopUp",
                            Title = "Ride Split Refund",
                            ChannelOrNote = $"Left Party #{s.Id}",
                            ReferenceCode = $"WF-REF-{Random.Shared.Next(1000, 9999)}",
                            Amount = p.SplitAmount,
                            BalanceAfter = user.WalletBalance
                        });
                    }
                }
                db.MatchParticipants.Remove(p);
                db.ChatMessages.Add(new ChatMessage
                {
                    RideSessionId = s.Id,
                    SenderUserId = p.PassengerUserId,
                    IsSystem = true,
                    Content = $"{names.GetValueOrDefault(p.PassengerUserId, "A member")} was removed after 10 minutes of inactivity."
                });
            }
            if (gone.Count > 0)
            {
                if (s.Status == "Matched" && s.Participants.Count(p => p.Status == "Accepted" && !gone.Contains(p)) == 0)
                    s.Status = "Open";
                changed.Add(s.Id);
            }
        }

        await db.SaveChangesAsync(ct);

        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated", cancellationToken: ct);
        foreach (var id in cancelled)
            await _hub.Clients.Group($"ride-{id}").SendAsync("PartyCancelled", new { rideSessionId = id, message = "The host was inactive for 10 minutes. Party cancelled." }, ct);
        foreach (var id in changed)
            await _hub.Clients.Group($"ride-{id}").SendAsync("PartyListUpdated", cancellationToken: ct);
    }
}
