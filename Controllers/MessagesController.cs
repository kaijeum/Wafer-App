using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Hubs;
using Wafer.Models;
using Wafer.Services;

namespace Wafer.Controllers;

[Authorize]
public class MessagesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHubContext<RideHub> _hub;

    public MessagesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IHubContext<RideHub> hub)
    {
        _db = db;
        _userManager = userManager;
        _hub = hub;
    }

    public async Task<IActionResult> Index(string tab = "primary")
    {
        var user = await _userManager.GetUserAsync(User);
        var threads = new List<ChatThreadItem>();

        if (user != null)
        {
            var dbSessions = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .Include(r => r.Messages).ThenInclude(m => m.SenderUser)
                .Where(r => r.Status != "Cancelled" &&
                            (r.HostUserId == user.Id ||
                             r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")))
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            foreach (var s in dbSessions)
            {
                var hostName = s.HostUser?.FullName ?? "Wayfriend";
                var memberNames = new List<string> { hostName.Split(' ')[0] };
                memberNames.AddRange(s.Participants
                    .Where(p => p.Status != "Rejected")
                    .Select(p => (p.PassengerUser?.FullName ?? "Wayfriend").Split(' ')[0]));
                var initials = string.Join("", hostName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();

                threads.Add(new ChatThreadItem
                {
                    Id = $"ride-{s.Id}",
                    RideSessionId = s.Id,
                    Title = $"{hostName.Split(' ')[0]} & Wayfriends ({s.DestinationHub})",
                    MembersHeader = string.Join(", ", memberNames.Distinct()),
                    VehicleLabel = $"{s.SeaterTier}-Seater GrabCar",
                    PartyCode = s.PartyCode,
                    AvatarInitials = string.IsNullOrWhiteSpace(initials) ? "WF" : initials,
                    AvatarBg = "#521908",
                    IsHighlighted = true,
                    Messages = s.Messages.OrderBy(m => m.SentAt).Select(m => new ChatBubbleItem
                    {
                        SenderId = m.SenderUserId,
                        SenderName = m.SenderUser?.FullName ?? "Wayfriend",
                        Initials = string.Join("", (m.SenderUser?.FullName ?? "WF").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant(),
                        Content = m.Content,
                        IsMine = m.SenderUserId == user.Id,
                        TimeLabel = m.SentAt.ToLocalTime().ToString("h:mm tt")
                    }).ToList()
                });
            }
        }

        ViewBag.ActiveTab = string.Equals(tab, "spam", StringComparison.OrdinalIgnoreCase) ? "spam" : "primary";
        return View(threads);
    }

    public async Task<IActionResult> Chat(string id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (!string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(id[5..], out var rideId))
        {
            var s = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .Include(r => r.Messages).ThenInclude(m => m.SenderUser)
                .FirstOrDefaultAsync(r => r.Id == rideId &&
                    (r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")));

            if (s != null)
            {
                var hostName = s.HostUser?.FullName ?? "Wayfriend";
                var memberNames = new List<string> { hostName.Split(' ')[0] };
                memberNames.AddRange(s.Participants
                    .Where(p => p.Status != "Rejected")
                    .Select(p => (p.PassengerUser?.FullName ?? "Wayfriend").Split(' ')[0]));

                var dbThread = new ChatThreadItem
                {
                    Id = $"ride-{s.Id}",
                    RideSessionId = s.Id,
                    Title = $"{hostName.Split(' ')[0]} & Wayfriends",
                    MembersHeader = string.Join(", ", memberNames.Distinct()),
                    VehicleLabel = $"{s.SeaterTier}-Seater GrabCar • {s.OriginHub} → {s.DestinationHub}",
                    PartyCode = s.PartyCode,
                    Messages = s.Messages.OrderBy(m => m.SentAt).Select(m => new ChatBubbleItem
                    {
                        SenderId = m.SenderUserId,
                        SenderName = m.SenderUser?.FullName ?? "Wayfriend",
                        Initials = string.Join("", (m.SenderUser?.FullName ?? "WF").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant(),
                        Content = m.Content,
                        IsMine = m.SenderUserId == user.Id,
                        TimeLabel = m.SentAt.ToLocalTime().ToString("h:mm tt")
                    }).ToList()
                };
                return View(dbThread);
            }
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(string id, string content)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var text = content?.Trim() ?? "";
        if (!string.IsNullOrEmpty(text) &&
            !string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(id[5..], out var rideId))
        {
            var isMember = await _db.RideSessions.AnyAsync(r => r.Id == rideId &&
                (r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")));
            if (!isMember) return Forbid();

            var msg = new ChatMessage
            {
                RideSessionId = rideId,
                SenderUserId = user.Id,
                Content = text.Length > 1000 ? text[..1000] : text
            };
            _db.ChatMessages.Add(msg);
            await _db.SaveChangesAsync();

            var initials = string.Join("", user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
            var cleanInitials = string.IsNullOrWhiteSpace(initials) ? "WF" : initials;

            // Broadcast via SignalR to other devices in this ride chat
            await _hub.Clients.Group($"ride-{rideId}").SendAsync("ReceiveMessage", new
            {
                senderUserId = user.Id,
                senderName = user.FullName,
                initials = cleanInitials,
                content = msg.Content,
                sentAt = msg.SentAt,
                timeLabel = msg.SentAt.ToLocalTime().ToString("h:mm tt")
            });

            var bubble = new ChatBubbleItem
            {
                SenderId = user.Id,
                SenderName = user.FullName,
                Initials = cleanInitials,
                Content = msg.Content,
                IsMine = true,
                TimeLabel = DateTime.Now.ToString("h:mm tt")
            };

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(bubble);

            return RedirectToAction(nameof(Chat), new { id });
        }

        return RedirectToAction(nameof(Index));
    }
}
