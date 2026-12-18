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

    private string ResolveThreadGroup(string threadId)
    {
        if (!string.IsNullOrWhiteSpace(threadId) &&
            threadId.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(threadId[5..], out var rideId))
        {
            return Group(rideId);
        }
        if (!string.IsNullOrWhiteSpace(threadId) &&
            threadId.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
        {
            var otherId = threadId[3..].Trim();
            return DmGroup(UserId, otherId);
        }
        return string.Empty;
    }

    public async Task StartCall(string threadId, string callType)
    {
        var grp = ResolveThreadGroup(threadId);
        if (string.IsNullOrEmpty(grp)) return;
        var caller = await _db.Users.FirstOrDefaultAsync(u => u.Id == UserId);
        await Clients.OthersInGroup(grp).SendAsync("IncomingCall", new
        {
            callerId = UserId,
            callerName = caller?.FullName ?? "Wayfriend",
            callerAvatar = caller?.AvatarUrl,
            callType = callType == "video" ? "video" : "audio",
            threadId
        });
    }

    public async Task SendWebRtcSignal(string threadId, string signalType, string payload)
    {
        var grp = ResolveThreadGroup(threadId);
        if (string.IsNullOrEmpty(grp)) return;
        await Clients.OthersInGroup(grp).SendAsync("ReceiveWebRtcSignal", new
        {
            senderId = UserId,
            signalType,
            payload
        });
    }

    public async Task EndCall(string threadId)
    {
        var grp = ResolveThreadGroup(threadId);
        if (string.IsNullOrEmpty(grp)) return;
        await Clients.OthersInGroup(grp).SendAsync("CallEnded", new
        {
            senderId = UserId,
            threadId
        });
    }

    public async Task SendTyping(string threadId, bool isTyping)
    {
        var grp = ResolveThreadGroup(threadId);
        if (string.IsNullOrEmpty(grp)) return;
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == UserId);
        var firstName = (user?.FullName ?? "Wayfriend").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfriend";
        await Clients.OthersInGroup(grp).SendAsync("UserTyping", new
        {
            userId = UserId,
            name = firstName,
            isTyping
        });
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
