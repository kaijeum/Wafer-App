using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;

namespace Wafer.Hubs;

[Authorize]
public class RideHub : Hub
{
    private readonly ApplicationDbContext _db;
    public RideHub(ApplicationDbContext db) => _db = db;

    private string UserId => Context.UserIdentifier!;
    private static string Group(int id) => $"ride-{id}";

    private async Task EnsureMember(int rideId)
    {
        var userId = UserId;
        var allowed = await _db.RideSessions.AnyAsync(r => r.Id == rideId &&
            (r.HostUserId == userId ||
             r.Participants.Any(p => p.PassengerUserId == userId)));
        if (!allowed) throw new HubException("You are not part of this ride.");
    }

    public async Task JoinRideGroup(int rideSessionId)
    {
        await EnsureMember(rideSessionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(rideSessionId));

        var cutoff = DateTime.UtcNow.AddHours(-48);
        var history = await _db.ChatMessages
            .Where(m => m.RideSessionId == rideSessionId && m.SentAt >= cutoff)
            .OrderBy(m => m.SentAt)
            .Select(m => new { m.SenderUserId, m.Content, m.SentAt })
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadHistory", history);
    }

    public async Task SendMessage(int rideSessionId, string content)
    {
        await EnsureMember(rideSessionId);
        content = content?.Trim() ?? "";
        if (content.Length is 0 or > 1000)
            throw new HubException("Message must be 1 to 1000 characters.");

        var message = new ChatMessage
        {
            RideSessionId = rideSessionId,
            SenderUserId = UserId,
            Content = content
        };
        _db.ChatMessages.Add(message);
        await _db.SaveChangesAsync();

        await Clients.Group(Group(rideSessionId)).SendAsync("ReceiveMessage",
            new { message.SenderUserId, message.Content, message.SentAt });
    }
}