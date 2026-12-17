using System.Text.Json;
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
    private readonly IWebHostEnvironment _env;

    public MessagesController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IHubContext<RideHub> hub,
        IWebHostEnvironment env)
    {
        _db = db;
        _userManager = userManager;
        _hub = hub;
        _env = env;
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
                .Where(r => r.HostUserId == user.Id ||
                            r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected"))
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            foreach (var s in dbSessions)
            {
                var hostName = s.HostUser?.FullName ?? "Wayfriend";
                var members = BuildMembersList(s);
                var memberNames = members.Select(m => m.FirstName).Distinct().ToList();
                var initials = GetInitials(hostName);

                threads.Add(new ChatThreadItem
                {
                    Id = $"ride-{s.Id}",
                    RideSessionId = s.Id,
                    Title = $"{hostName.Split(' ')[0]} & Wayfriends ({s.DestinationHub})",
                    MembersHeader = string.Join(", ", memberNames),
                    VehicleLabel = $"{s.SeaterTier}-Seater GrabCar",
                    PartyCode = s.PartyCode,
                    AvatarInitials = initials,
                    AvatarUrl = AvatarHelper.CleanUrl(s.HostUser?.AvatarUrl),
                    AvatarBg = "#521908",
                    IsHighlighted = true,
                    PartyStatus = s.Status,
                    Members = members,
                    Messages = s.Messages.OrderBy(m => m.SentAt).Select(m => new ChatBubbleItem
                    {
                        Id = m.Id,
                        SenderId = m.SenderUserId,
                        SenderName = m.SenderUser?.FullName ?? "Wayfriend",
                        Initials = GetInitials(m.SenderUser?.FullName),
                        AvatarUrl = AvatarHelper.CleanUrl(m.SenderUser?.AvatarUrl),
                        IsSystem = m.IsSystem,
                        IsUnsent = m.IsUnsent,
                        Content = m.Content,
                        AttachmentUrl = m.AttachmentUrl,
                        AttachmentType = m.AttachmentType,
                        AttachmentName = m.AttachmentName,
                        ReplyToMessageId = m.ReplyToMessageId,
                        ReplyToSenderName = m.ReplyToSenderName,
                        ReplyToPreview = m.ReplyToPreview,
                        Reactions = ParseReactions(m.ReactionsJson),
                        IsMine = m.SenderUserId == user.Id,
                        TimeLabel = m.SentAt.ToLocalTime().ToString("h:mm tt"),
                        SentAtUtc = m.SentAt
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
                var members = BuildMembersList(s);
                var memberNames = members.Select(m => m.FirstName).Distinct().ToList();
                var votes = await _db.ChatKickVotes
                    .Where(v => v.RideSessionId == s.Id)
                    .ToListAsync();

                var dbThread = new ChatThreadItem
                {
                    Id = $"ride-{s.Id}",
                    RideSessionId = s.Id,
                    Title = $"{hostName.Split(' ')[0]} & Wayfriends",
                    MembersHeader = string.Join(", ", memberNames),
                    VehicleLabel = $"{s.SeaterTier}-Seater GrabCar • {s.OriginHub} → {s.DestinationHub}",
                    PartyCode = s.PartyCode,
                    PartyStatus = s.Status,
                    LastActivityUtc = s.Messages.OrderByDescending(m => m.SentAt).Select(m => (DateTime?)m.SentAt).FirstOrDefault() ?? s.CreatedAt,
                    Members = members,
                    KickVoteCounts = votes.GroupBy(v => v.TargetUserId).ToDictionary(g => g.Key, g => g.Count()),
                    MyKickVotes = votes.Where(v => v.VoterUserId == user.Id).Select(v => v.TargetUserId).Distinct().ToList(),
                    Messages = s.Messages.OrderBy(m => m.SentAt).Select(m => new ChatBubbleItem
                    {
                        Id = m.Id,
                        SenderId = m.SenderUserId,
                        SenderName = m.SenderUser?.FullName ?? "Wayfriend",
                        Initials = GetInitials(m.SenderUser?.FullName),
                        AvatarUrl = AvatarHelper.CleanUrl(m.SenderUser?.AvatarUrl),
                        IsSystem = m.IsSystem,
                        IsUnsent = m.IsUnsent,
                        Content = m.Content,
                        AttachmentUrl = m.AttachmentUrl,
                        AttachmentType = m.AttachmentType,
                        AttachmentName = m.AttachmentName,
                        ReplyToMessageId = m.ReplyToMessageId,
                        ReplyToSenderName = m.ReplyToSenderName,
                        ReplyToPreview = m.ReplyToPreview,
                        Reactions = ParseReactions(m.ReactionsJson),
                        IsMine = m.SenderUserId == user.Id,
                        TimeLabel = m.SentAt.ToLocalTime().ToString("h:mm tt"),
                        SentAtUtc = m.SentAt
                    }).ToList()
                };
                return View(dbThread);
            }
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(
        string id,
        string? content = null,
        IFormFile? attachment = null,
        string? attachmentType = null,
        int? replyToMessageId = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var text = content?.Trim() ?? "";
        if ((!string.IsNullOrEmpty(text) || (attachment != null && attachment.Length > 0)) &&
            !string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(id[5..], out var rideId))
        {
            var isMember = await _db.RideSessions.AnyAsync(r => r.Id == rideId &&
                r.Status != "Cancelled" && r.Status != "Expired" &&
                (r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")));
            if (!isMember) return Forbid();

            string? savedUrl = null;
            string? resolvedType = null;
            string? originalName = null;

            if (attachment != null && attachment.Length > 0 && attachment.Length <= 15 * 1024 * 1024)
            {
                var ext = Path.GetExtension(attachment.FileName).ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(ext)) ext = attachmentType == "audio" ? ".webm" : ".jpg";

                var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
                    ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
                    : _env.WebRootPath;
                var chatUploads = Path.Combine(webRoot, "uploads", "chat");
                Directory.CreateDirectory(chatUploads);

                var fileName = $"{Guid.NewGuid()}{ext}";
                var fullPath = Path.Combine(chatUploads, fileName);
                await using (var fs = new FileStream(fullPath, FileMode.Create))
                {
                    await attachment.CopyToAsync(fs);
                }

                savedUrl = $"/uploads/chat/{fileName}";
                originalName = Path.GetFileName(attachment.FileName);
                if (attachmentType == "audio" || ext is ".webm" or ".ogg" or ".mp3" or ".wav" or ".m4a")
                    resolvedType = "audio";
                else if (attachmentType == "image" || ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif")
                    resolvedType = "image";
                else
                    resolvedType = "file";

                if (string.IsNullOrEmpty(text))
                {
                    text = resolvedType switch
                    {
                        "audio" => "",
                        "image" => "",
                        _ => originalName ?? "Attachment"
                    };
                }
            }

            string? replySender = null;
            string? replyPreview = null;
            if (replyToMessageId.HasValue)
            {
                var targetMsg = await _db.ChatMessages
                    .Include(m => m.SenderUser)
                    .FirstOrDefaultAsync(m => m.Id == replyToMessageId.Value && m.RideSessionId == rideId);
                if (targetMsg != null && !targetMsg.IsUnsent)
                {
                    replySender = targetMsg.SenderUser?.FullName ?? "Wayfriend";
                    replyPreview = string.IsNullOrWhiteSpace(targetMsg.Content)
                        ? (targetMsg.AttachmentType == "image" ? "Photo" : "Attachment")
                        : (targetMsg.Content.Length > 60 ? targetMsg.Content[..60] + "..." : targetMsg.Content);
                }
            }

            var msg = new ChatMessage
            {
                RideSessionId = rideId,
                SenderUserId = user.Id,
                Content = text.Length > 1000 ? text[..1000] : text,
                AttachmentUrl = savedUrl,
                AttachmentType = resolvedType,
                AttachmentName = originalName,
                ReplyToMessageId = replyToMessageId,
                ReplyToSenderName = replySender,
                ReplyToPreview = replyPreview
            };
            _db.ChatMessages.Add(msg);
            await _db.SaveChangesAsync();

            var cleanInitials = GetInitials(user.FullName);

            await _hub.Clients.Group($"ride-{rideId}").SendAsync("ReceiveMessage", new
            {
                id = msg.Id,
                senderUserId = user.Id,
                senderName = user.FullName,
                initials = cleanInitials,
                avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                isSystem = false,
                isUnsent = false,
                content = msg.Content,
                attachmentUrl = msg.AttachmentUrl,
                attachmentType = msg.AttachmentType,
                attachmentName = msg.AttachmentName,
                replyToMessageId = msg.ReplyToMessageId,
                replyToSenderName = msg.ReplyToSenderName,
                replyToPreview = msg.ReplyToPreview,
                reactions = new Dictionary<string, List<string>>(),
                sentAt = msg.SentAt,
                timeLabel = msg.SentAt.ToLocalTime().ToString("h:mm tt")
            });

            var bubble = new ChatBubbleItem
            {
                Id = msg.Id,
                SenderId = user.Id,
                SenderName = user.FullName,
                Initials = cleanInitials,
                AvatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                Content = msg.Content,
                AttachmentUrl = msg.AttachmentUrl,
                AttachmentType = msg.AttachmentType,
                AttachmentName = msg.AttachmentName,
                ReplyToMessageId = msg.ReplyToMessageId,
                ReplyToSenderName = msg.ReplyToSenderName,
                ReplyToPreview = msg.ReplyToPreview,
                IsMine = true,
                TimeLabel = DateTime.Now.ToString("h:mm tt")
            };

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(bubble);

            return RedirectToAction(nameof(Chat), new { id });
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Unsend(string id, int messageId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) && int.TryParse(id[5..], out var rideId))
        {
            var msg = await _db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId && m.RideSessionId == rideId && m.SenderUserId == user.Id);
            if (msg == null) return NotFound();

            msg.IsUnsent = true;
            msg.Content = "Message unsent";
            msg.AttachmentUrl = null;
            msg.AttachmentType = null;
            msg.AttachmentName = null;
            await _db.SaveChangesAsync();

            await _hub.Clients.Group($"ride-{rideId}").SendAsync("MessageUnsent", new { messageId = msg.Id });
            return Json(new { ok = true, messageId = msg.Id });
        }
        return BadRequest();
    }

    [HttpPost]
    public async Task<IActionResult> React(string id, int messageId, string emoji)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) && int.TryParse(id[5..], out var rideId))
        {
            var msg = await _db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId && m.RideSessionId == rideId);
            if (msg == null || msg.IsUnsent) return NotFound();

            var map = ParseReactions(msg.ReactionsJson);
            var cleanEmoji = (emoji ?? "❤️").Trim();
            if (!map.ContainsKey(cleanEmoji)) map[cleanEmoji] = new List<string>();
            if (map[cleanEmoji].Contains(user.Id))
                map[cleanEmoji].Remove(user.Id);
            else
                map[cleanEmoji].Add(user.Id);

            if (map[cleanEmoji].Count == 0) map.Remove(cleanEmoji);
            msg.ReactionsJson = JsonSerializer.Serialize(map);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group($"ride-{rideId}").SendAsync("MessageReacted", new { messageId = msg.Id, reactions = map });
            return Json(new { ok = true, messageId = msg.Id, reactions = map });
        }
        return BadRequest();
    }

    [HttpPost]
    public async Task<IActionResult> PingInactivity(string id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        if (string.IsNullOrWhiteSpace(id) || !id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) || !int.TryParse(id[5..], out var rideId))
            return BadRequest();

        var session = await _db.RideSessions
            .Include(r => r.Messages)
            .FirstOrDefaultAsync(r => r.Id == rideId);
        if (session == null) return NotFound();

        if (session.Status == "Cancelled" || session.Status == "Expired")
        {
            return Json(new
            {
                expired = true,
                message = session.Status == "Cancelled" ? "The host has cancelled the party." : "Chat expired. Users inactive."
            });
        }

        var lastMsg = session.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault();
        var lastUserMsg = session.Messages
            .Where(m => m.Content != "Are you still there?")
            .OrderByDescending(m => m.SentAt)
            .FirstOrDefault();

        var lastUserTime = lastUserMsg?.SentAt ?? session.CreatedAt;
        var idleMins = (DateTime.UtcNow - lastUserTime).TotalMinutes;

        if (idleMins >= 15.0)
        {
            session.Status = "Expired";
            var expMsg = new ChatMessage
            {
                RideSessionId = rideId,
                SenderUserId = session.HostUserId,
                IsSystem = true,
                Content = "Chat expired. Users inactive."
            };
            _db.ChatMessages.Add(expMsg);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group($"ride-{rideId}").SendAsync("ReceiveMessage", new
            {
                senderUserId = "system",
                senderName = "Wayfer System",
                initials = "WF",
                isSystem = true,
                content = expMsg.Content,
                sentAt = expMsg.SentAt,
                timeLabel = expMsg.SentAt.ToLocalTime().ToString("h:mm tt")
            });
            await _hub.Clients.Group($"ride-{rideId}").SendAsync("ChatExpired", new { message = "Chat expired. Users inactive." });
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");

            return Json(new { expired = true, message = "Chat expired. Users inactive." });
        }

        var sinceLastPrompt = lastMsg != null && lastMsg.Content == "Are you still there?"
            ? (DateTime.UtcNow - lastMsg.SentAt).TotalMinutes
            : idleMins;

        if (idleMins >= 5.0 && sinceLastPrompt >= 5.0)
        {
            var pingMsg = new ChatMessage
            {
                RideSessionId = rideId,
                SenderUserId = session.HostUserId,
                IsSystem = true,
                Content = "Are you still there?"
            };
            _db.ChatMessages.Add(pingMsg);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group($"ride-{rideId}").SendAsync("ReceiveMessage", new
            {
                senderUserId = "system",
                senderName = "Wayfer System",
                initials = "WF",
                isSystem = true,
                content = pingMsg.Content,
                sentAt = pingMsg.SentAt,
                timeLabel = pingMsg.SentAt.ToLocalTime().ToString("h:mm tt")
            });

            return Json(new { prompted = true, idleMinutes = Math.Round(idleMins, 1) });
        }

        return Json(new { expired = false, idleMinutes = Math.Round(idleMins, 1) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VoteKick(string id, string targetUserId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        if (!string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(id[5..], out var rideId) &&
            !string.IsNullOrWhiteSpace(targetUserId) &&
            targetUserId != user.Id)
        {
            var session = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == rideId);

            if (session == null) return RedirectToAction(nameof(Index));

            var alreadyVoted = await _db.ChatKickVotes.AnyAsync(v =>
                v.RideSessionId == rideId && v.TargetUserId == targetUserId && v.VoterUserId == user.Id);

            if (!alreadyVoted)
            {
                _db.ChatKickVotes.Add(new ChatKickVote
                {
                    RideSessionId = rideId,
                    TargetUserId = targetUserId,
                    VoterUserId = user.Id
                });
                await _db.SaveChangesAsync();
            }

            var totalMembers = 1 + session.Participants.Count(p => p.Status != "Rejected");
            var requiredVotes = totalMembers <= 2 ? 1 : Math.Max(2, (int)Math.Ceiling((totalMembers - 1) / 2.0));
            var currentVotes = await _db.ChatKickVotes.CountAsync(v => v.RideSessionId == rideId && v.TargetUserId == targetUserId);

            if (currentVotes >= requiredVotes)
            {
                var targetName = "Wayfriend";
                if (session.HostUserId == targetUserId)
                {
                    targetName = session.HostUser?.FullName ?? "Host";
                    var nextHost = session.Participants.Where(p => p.Status != "Rejected").OrderBy(p => p.JoinedAt).FirstOrDefault();
                    if (nextHost != null)
                    {
                        session.HostUserId = nextHost.PassengerUserId;
                        session.HostSeat = nextHost.ChosenSeat;
                        _db.MatchParticipants.Remove(nextHost);
                    }
                    else
                    {
                        session.Status = "Cancelled";
                    }
                }
                else
                {
                    var part = session.Participants.FirstOrDefault(p => p.PassengerUserId == targetUserId && p.Status != "Rejected");
                    if (part != null)
                    {
                        targetName = part.PassengerUser?.FullName ?? "Wayfriend";
                        _db.MatchParticipants.Remove(part);
                    }
                }

                // Revert to Open so another Wayfriend can join if seats are now available
                if (session.Status == "Matched") session.Status = "Open";

                var oldVotes = await _db.ChatKickVotes.Where(v => v.RideSessionId == rideId && v.TargetUserId == targetUserId).ToListAsync();
                _db.ChatKickVotes.RemoveRange(oldVotes);

                var kickMsg = $"{targetName} was removed from the party by group vote.";
                _db.ChatMessages.Add(new ChatMessage
                {
                    RideSessionId = rideId,
                    SenderUserId = user.Id,
                    IsSystem = true,
                    Content = kickMsg
                });
                await _db.SaveChangesAsync();

                var kickMembers = BuildMembersList(session);
                await _hub.Clients.Group($"ride-{rideId}").SendAsync("MembersUpdated", new
                {
                    members = kickMembers,
                    membersHeader = string.Join(", ", kickMembers.Select(m => m.FirstName).Distinct())
                });

                await _hub.Clients.Group($"ride-{rideId}").SendAsync("MemberKicked", new { targetUserId, targetName });
                await _hub.Clients.Group($"ride-{rideId}").SendAsync("ReceiveMessage", new
                {
                    senderUserId = user.Id,
                    senderName = user.FullName,
                    initials = GetInitials(user.FullName),
                    avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                    isSystem = true,
                    content = kickMsg,
                    sentAt = DateTime.UtcNow,
                    timeLabel = DateTime.Now.ToString("h:mm tt")
                });
                await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
                TempData["ToastMessage"] = $"{targetName} was removed by vote.";
            }
            else
            {
                TempData["ToastMessage"] = $"Vote recorded ({currentVotes}/{requiredVotes} to kick).";
            }
        }

        return RedirectToAction(nameof(Chat), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LeaveChat(string id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (!string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(id[5..], out var rideId))
        {
            var session = await _db.RideSessions
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == rideId);

            if (session != null)
            {
                var leftMessage = $"{user.FullName} wants to leave the queue.";
                if (session.HostUserId == user.Id)
                {
                    var nextHost = session.Participants
                        .Where(p => p.Status != "Rejected")
                        .OrderBy(p => p.JoinedAt)
                        .FirstOrDefault();

                    if (nextHost != null)
                    {
                        session.HostUserId = nextHost.PassengerUserId;
                        session.HostSeat = nextHost.ChosenSeat;
                        _db.MatchParticipants.Remove(nextHost);
                        if (session.Status == "Matched") session.Status = "Open";
                        var nextName = nextHost.PassengerUser?.FullName ?? "a Wayfriend";
                        leftMessage = $"{user.FullName} wants to leave the queue and left the chat. {nextName} is now the host.";
                    }
                    else
                    {
                        session.Status = "Cancelled";
                        leftMessage = $"{user.FullName} closed and left the queue.";
                    }
                }
                else
                {
                    var part = session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id && p.Status != "Rejected");
                    if (part != null)
                    {
                        if (string.Equals(part.PaymentMethod, "Wallet", StringComparison.OrdinalIgnoreCase) &&
                            part.SplitAmount > 0 &&
                            session.Status != "Completed")
                        {
                            user.WalletBalance += part.SplitAmount;
                            await _userManager.UpdateAsync(user);
                            _db.WalletTransactions.Add(new WalletTransaction
                            {
                                UserId = user.Id,
                                Type = "TopUp",
                                Title = "Ride Split Refund",
                                ChannelOrNote = $"Left Group Chat #{rideId}",
                                ReferenceCode = $"WF-REF-{Random.Shared.Next(1000, 9999)}",
                                Amount = part.SplitAmount,
                                BalanceAfter = user.WalletBalance
                            });
                        }

                        _db.MatchParticipants.Remove(part);
                        if (session.Status == "Matched") session.Status = "Open";
                    }
                }

                _db.ChatMessages.Add(new ChatMessage
                {
                    RideSessionId = rideId,
                    SenderUserId = user.Id,
                    IsSystem = true,
                    Content = leftMessage
                });
                await _db.SaveChangesAsync();

                var updatedSession = await _db.RideSessions
                    .Include(r => r.HostUser)
                    .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                    .FirstOrDefaultAsync(r => r.Id == rideId);
                if (updatedSession != null)
                {
                    var members = BuildMembersList(updatedSession);
                    await _hub.Clients.Group($"ride-{rideId}").SendAsync("MembersUpdated", new
                    {
                        members,
                        membersHeader = string.Join(", ", members.Select(m => m.FirstName).Distinct())
                    });
                }

                await _hub.Clients.Group($"ride-{rideId}").SendAsync("ReceiveMessage", new
                {
                    senderUserId = user.Id,
                    senderName = user.FullName,
                    initials = GetInitials(user.FullName),
                    isSystem = true,
                    content = leftMessage,
                    sentAt = DateTime.UtcNow,
                    timeLabel = DateTime.Now.ToString("h:mm tt")
                });
                await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");

                TempData["ToastMessage"] = "You left the group chat.";
            }
        }

        return RedirectToAction(nameof(Index));
    }

    private static Dictionary<string, List<string>> ParseReactions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json) ?? new();
        }
        catch
        {
            return new();
        }
    }

    private static List<PartyMemberItem> BuildMembersList(RideSession s)
    {
        var hostName = s.HostUser?.FullName ?? "Wayfriend";
        var members = new List<PartyMemberItem>
        {
            new PartyMemberItem
            {
                UserId = s.HostUserId,
                FullName = hostName,
                FirstName = hostName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Host",
                Initials = GetInitials(hostName),
                AvatarUrl = AvatarHelper.CleanUrl(s.HostUser?.AvatarUrl),
                Destination = s.DestinationHub,
                Mbti = s.HostUser?.Mbti ?? "ENFP",
                Seat = s.HostSeat,
                IsHost = true,
                AvatarBg = "#521908"
            }
        };

        var colors = new[] { "#CA7B42", "#823919", "#D93848", "#9B5A32", "#6E5B4E" };
        var idx = 0;
        foreach (var p in s.Participants.Where(p => p.Status != "Rejected"))
        {
            var pName = p.PassengerUser?.FullName ?? "Wayfriend";
            members.Add(new PartyMemberItem
            {
                UserId = p.PassengerUserId,
                FullName = pName,
                FirstName = pName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfriend",
                Initials = GetInitials(pName),
                AvatarUrl = AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl),
                Destination = p.PassengerUser?.Destination ?? s.DestinationHub,
                Mbti = p.PassengerUser?.Mbti ?? "ENFP",
                Seat = p.ChosenSeat,
                IsHost = false,
                AvatarBg = colors[idx++ % colors.Length]
            });
        }

        return members;
    }

    private static string GetInitials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "WF";
        var initials = string.Join("", fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
        return string.IsNullOrWhiteSpace(initials) ? "WF" : initials;
    }
}
