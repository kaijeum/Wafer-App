using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;
using Wafer.Services;

namespace Wafer.Hubs;

[Authorize]
public class RideHub : Hub
{
    private static readonly ConcurrentDictionary<string, HashSet<string>> ActiveUserConnections = new();
    private readonly ApplicationDbContext _db;
    public RideHub(ApplicationDbContext db) => _db = db;

    private string UserId => Context.UserIdentifier!;
    private static string Group(int id) => $"ride-{id}";

    public override Task OnConnectedAsync()
    {
        var uid = Context.UserIdentifier;
        if (!string.IsNullOrEmpty(uid))
        {
            var set = ActiveUserConnections.GetOrAdd(uid, _ => new HashSet<string>());
            lock (set)
            {
                set.Add(Context.ConnectionId);
            }
        }
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        var uid = Context.UserIdentifier;
        if (!string.IsNullOrEmpty(uid) && ActiveUserConnections.TryGetValue(uid, out var set))
        {
            lock (set)
            {
                set.Remove(Context.ConnectionId);
                if (set.Count == 0)
                {
                    ActiveUserConnections.TryRemove(uid, out _);
                }
            }
        }
        return base.OnDisconnectedAsync(exception);
    }

    private async Task EnsureMember(int rideId)
    {
        var userId = UserId;
        var allowed = await _db.RideSessions.AnyAsync(r => r.Id == rideId &&
            (r.HostUserId == userId ||
             r.Participants.Any(p => p.PassengerUserId == userId && p.Status != "Rejected")));
        if (!allowed) throw new HubException("You are not part of this ride.");
    }

    public Task JoinDiscoverLobby()
    {
        return Groups.AddToGroupAsync(Context.ConnectionId, "discover-lobby");
    }

    public static string DmGroup(string userA, string userB)
        => string.CompareOrdinal(userA, userB) <= 0 ? $"dm-{userA}-{userB}" : $"dm-{userB}-{userA}";

    public Task JoinDmGroup(string otherUserId)
    {
        if (string.IsNullOrWhiteSpace(otherUserId)) return Task.CompletedTask;
        return Groups.AddToGroupAsync(Context.ConnectionId, DmGroup(UserId, otherUserId.Trim()));
    }

    public async Task JoinRideGroup(int rideSessionId)
    {
        await EnsureMember(rideSessionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(rideSessionId));

        var cutoff = DateTime.UtcNow.AddHours(-48);
        var history = await _db.ChatMessages
            .Include(m => m.SenderUser)
            .Where(m => m.RideSessionId == rideSessionId && m.SentAt >= cutoff)
            .OrderBy(m => m.SentAt)
            .Select(m => new
            {
                senderUserId = m.SenderUserId,
                senderName = m.SenderUser != null ? m.SenderUser.FullName : "Wayfriend",
                content = m.Content,
                sentAt = m.SentAt
            })
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadHistory", history);
    }

    // -------------------------------------------------------------------
    // Scheduled Departure & Proximity Timer
    // -------------------------------------------------------------------
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> LastLocationWrite = new();

    private static object RiderPayload(string userId, string name, string initials, string? avatarUrl, bool isHost, RideProximity.Snapshot snap)
        => new
        {
            userId,
            name,
            initials,
            avatarUrl,
            isHost,
            lat = snap.Lat,
            lng = snap.Lng,
            hasLiveLocation = snap.HasLiveLocation,
            distanceMeters = snap.DistanceMeters,
            etaMinutes = snap.EtaMinutes,
            etaSeconds = snap.EtaSeconds,
            arrived = snap.Arrived
        };

    /// <summary>
    /// Joins the ride's group for live proximity pushes (no chat history replay) and returns the
    /// current per-rider snapshot plus the server clock so the client can correct for clock drift.
    /// </summary>
    public async Task<object> JoinProximityGroup(int rideSessionId)
    {
        await EnsureMember(rideSessionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(rideSessionId));
        return await BuildProximitySnapshot(rideSessionId);
    }

    private async Task<object> BuildProximitySnapshot(int rideSessionId)
    {
        var session = await _db.RideSessions
            .AsNoTracking()
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .FirstAsync(r => r.Id == rideSessionId);

        var riders = new List<object>
        {
            RiderPayload(session.HostUserId, session.HostUser?.FullName ?? "Host", Initials(session.HostUser?.FullName),
                AvatarHelper.CleanUrl(session.HostUser?.AvatarUrl), true, RideProximity.ForHost(session))
        };
        foreach (var p in session.Participants.Where(p => p.Status == "Accepted"))
        {
            riders.Add(RiderPayload(p.PassengerUserId, p.PassengerUser?.FullName ?? "Wayfriend", Initials(p.PassengerUser?.FullName),
                AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl), false, RideProximity.ForParticipant(p, session)));
        }

        return new
        {
            rideSessionId,
            hubLat = session.PickupLatitude,
            hubLng = session.PickupLongitude,
            departureUtc = RideProximity.ToUtcIso(session.DepartureTime),
            serverNowUtc = DateTime.UtcNow.ToString("O"),
            riders
        };
    }

    /// <summary>
    /// A rider reports their GPS fix. Stores it as the breadcrumb and pushes the recalculated
    /// distance / ETA to everyone in the ride group. Uses its own event so the existing
    /// chat / marker / PartyListUpdated flows are untouched.
    /// </summary>
    public async Task UpdateLocation(int rideSessionId, double lat, double lng)
    {
        if (double.IsNaN(lat) || double.IsNaN(lng) || lat is < -90 or > 90 || lng is < -180 or > 180)
            throw new HubException("Invalid coordinates.");

        await EnsureMember(rideSessionId);
        var userId = UserId;

        // Cheap server-side throttle: at most one write per rider every 2 seconds.
        var throttleKey = $"{rideSessionId}:{userId}";
        var now = DateTime.UtcNow;
        if (LastLocationWrite.TryGetValue(throttleKey, out var last) && (now - last).TotalSeconds < 2) return;
        LastLocationWrite[throttleKey] = now;

        var session = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .FirstOrDefaultAsync(r => r.Id == rideSessionId);
        if (session == null) return;

        RideProximity.Snapshot snap;
        string name, initials;
        string? avatar;
        bool isHost = session.HostUserId == userId;

        if (isHost)
        {
            RideProximity.HostCrumbs[session.Id] = (lat, lng);
            snap = RideProximity.ForHost(session);
            name = session.HostUser?.FullName ?? "Host";
            avatar = session.HostUser?.AvatarUrl;
        }
        else
        {
            var p = session.Participants.FirstOrDefault(x => x.PassengerUserId == userId && x.Status == "Accepted");
            if (p == null) return; // pending riders are not tracked
            p.CurrentCrumbLat = lat;
            p.CurrentCrumbLng = lng;
            await _db.SaveChangesAsync();
            snap = RideProximity.ForParticipant(p, session);
            name = p.PassengerUser?.FullName ?? "Wayfriend";
            avatar = p.PassengerUser?.AvatarUrl;
        }
        initials = Initials(name);

        await Clients.Group(Group(rideSessionId)).SendAsync("RiderLocationUpdated", new
        {
            rideSessionId,
            serverNowUtc = now.ToString("O"),
            rider = RiderPayload(userId, name, initials, AvatarHelper.CleanUrl(avatar), isHost, snap)
        });
    }

    private static string Initials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "WF";
        var i = string.Join("", fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
        return string.IsNullOrWhiteSpace(i) ? "WF" : i;
    }

    public async Task SendMessage(int rideSessionId, string content)
    {
        await EnsureMember(rideSessionId);
        content = content?.Trim() ?? "";
        if (content.Length is 0 or > 1000)
            throw new HubException("Message must be 1 to 1000 characters.");

        var sender = await _db.Users.FirstOrDefaultAsync(u => u.Id == UserId);
        var senderName = sender?.FullName ?? "Wayfriend";
        var initials = string.Join("", senderName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();

        var message = new ChatMessage
        {
            RideSessionId = rideSessionId,
            SenderUserId = UserId,
            Content = content
        };
        _db.ChatMessages.Add(message);
        await _db.SaveChangesAsync();

        await Clients.Group(Group(rideSessionId)).SendAsync("ReceiveMessage", new
        {
            id = message.Id,
            senderUserId = message.SenderUserId,
            senderName,
            initials = string.IsNullOrWhiteSpace(initials) ? "WF" : initials,
            avatarUrl = AvatarHelper.CleanUrl(sender?.AvatarUrl),
            content = message.Content,
            sentAt = message.SentAt,
            timeLabel = WayferTimeHelper.FormatShortTime(message.SentAt)
        });
    }
}
