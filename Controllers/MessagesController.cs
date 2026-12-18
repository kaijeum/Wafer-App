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
    private readonly ZoomCallService _zoom;

    public MessagesController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IHubContext<RideHub> hub,
        IWebHostEnvironment env,
        ZoomCallService zoom)
    {
        _db = db;
        _userManager = userManager;
        _hub = hub;
        _env = env;
        _zoom = zoom;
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
                var members = BuildMembersList(s);
                var memberNames = members.Select(m => m.FirstName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().Take(4).ToList();
                var groupTitle = $"[{s.PartyCode}] {string.Join(", ", memberNames)}";
                var lastMsgTime = s.Messages.OrderByDescending(m => m.SentAt).Select(m => (DateTime?)m.SentAt).FirstOrDefault() ?? s.CreatedAt;
                var acceptedCount = 1 + s.Participants.Count(p => p.Status == "Accepted");
                var (stageDisplay, stageIdx) = WayferTimeHelper.MapRideStage(s.Status, acceptedCount, s.SeaterTier);

                threads.Add(new ChatThreadItem
                {
                    Id = $"ride-{s.Id}",
                    RideSessionId = s.Id,
                    Title = groupTitle,
                    MembersHeader = string.Join(", ", memberNames),
                    VehicleLabel = $"{s.SeaterTier}-Seater GrabCar",
                    PartyCode = s.PartyCode,
                    AvatarInitials = string.Join("", members.Select(m => m.Initials).Take(2)),
                    AvatarUrl = null,
                    AvatarBg = "#521908",
                    IsGroupChat = true,
                    GroupInitials = members.Select(m => m.Initials).Take(4).ToList(),
                    IsHighlighted = true,
                    PartyStatus = s.Status,
                    RideStatusDisplay = stageDisplay,
                    RideStageIndex = stageIdx,
                    LastActivityUtc = lastMsgTime,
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
                        TimeLabel = WayferTimeHelper.FormatShortTime(m.SentAt),
                        SentAtUtc = WayferTimeHelper.EnsureUtc(m.SentAt)
                    }).ToList()
                });
            }

            // Load Private / Direct Message threads (Primary if shared party, else Spam)
            var dms = await _db.DirectMessages
                .Include(d => d.SenderUser)
                .Include(d => d.RecipientUser)
                .Where(d => d.SenderUserId == user.Id || d.RecipientUserId == user.Id)
                .OrderBy(d => d.SentAt)
                .ToListAsync();

            var dmGroups = dms.GroupBy(d => d.SenderUserId == user.Id ? d.RecipientUserId : d.SenderUserId);
            foreach (var g in dmGroups)
            {
                var otherId = g.Key;
                var first = g.First();
                var otherUser = first.SenderUserId == otherId ? first.SenderUser : first.RecipientUser;
                if (otherUser == null) continue;

                var sharedParty = await HaveSharedPartyAsync(user.Id, otherId);
                var lastDm = g.Last();
                threads.Add(new ChatThreadItem
                {
                    Id = $"dm-{otherId}",
                    RideSessionId = 0,
                    IsDirectMessage = true,
                    OtherUserId = otherId,
                    IsSpam = !sharedParty,
                    Title = otherUser.FullName,
                    MembersHeader = sharedParty ? "Wayfriend • Shared Party" : "Message Request • No Shared Party",
                    AvatarInitials = GetInitials(otherUser.FullName),
                    AvatarUrl = AvatarHelper.CleanUrl(otherUser.AvatarUrl),
                    AvatarBg = "#CA7B42",
                    LastActivityUtc = lastDm.SentAt,
                    Messages = g.Select(m => new ChatBubbleItem
                    {
                        Id = m.Id,
                        SenderId = m.SenderUserId,
                        SenderName = m.SenderUser?.FullName ?? "Wayfriend",
                        Initials = GetInitials(m.SenderUser?.FullName),
                        AvatarUrl = AvatarHelper.CleanUrl(m.SenderUser?.AvatarUrl),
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
                        TimeLabel = WayferTimeHelper.FormatShortTime(m.SentAt),
                        SentAtUtc = WayferTimeHelper.EnsureUtc(m.SentAt)
                    }).ToList()
                });
            }

            threads = threads.OrderByDescending(t => t.LastActivityUtc).ToList();

            ViewBag.Wayfriends = await _userManager.Users
                .Where(u => u.Id != user.Id)
                .OrderBy(u => u.FullName)
                .Take(25)
                .Select(u => new { u.Id, u.FullName, u.Handle, u.AvatarUrl })
                .ToListAsync();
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
                var members = BuildMembersList(s);
                var memberNames = members.Select(m => m.FirstName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().Take(4).ToList();
                var groupTitle = $"[{s.PartyCode}] {string.Join(", ", memberNames)}";
                var votes = await _db.ChatKickVotes
                    .Where(v => v.RideSessionId == s.Id)
                    .ToListAsync();

                var isHost = s.HostUserId == user.Id;
                var acceptedParts = s.Participants.Where(p => p.Status == "Accepted").ToList();
                var myPart = isHost ? null : acceptedParts.FirstOrDefault(p => p.PassengerUserId == user.Id);
                var totalConfirmed = 1 + acceptedParts.Count;
                var bookedCount = (s.HostBooked ? 1 : 0) + acceptedParts.Count(p => p.HasBooked);
                var boardedCount = (s.HostBoarded ? 1 : 0) + acceptedParts.Count(p => p.HasBoarded);
                var (stageDisplay, stageIdx) = WayferTimeHelper.MapRideStage(s.Status, totalConfirmed, s.SeaterTier);
                var splitFare = myPart?.SplitAmount ?? Math.Ceiling(s.EstimatedTotalFare / Math.Max(1, s.SeaterTier));

                var dbThread = new ChatThreadItem
                {
                    Id = $"ride-{s.Id}",
                    RideSessionId = s.Id,
                    IsGroupChat = true,
                    GroupInitials = members.Select(m => m.Initials).Take(4).ToList(),
                    Title = groupTitle,
                    MembersHeader = string.Join(", ", memberNames),
                    VehicleLabel = $"{s.SeaterTier}-Seater GrabCar • {s.OriginHub} → {s.DestinationHub}",
                    Origin = s.OriginHub,
                    Destination = s.DestinationHub,
                    SeaterTier = s.SeaterTier,
                    RideProvider = s.RideProvider,
                    PartyCode = s.PartyCode,
                    BoardingPin = s.BoardingPin,
                    BookingReferenceCode = s.BookingReferenceCode,
                    PartyStatus = s.Status,
                    RideStatusDisplay = stageDisplay,
                    RideStageIndex = stageIdx,
                    DepartureLabel = WayferTimeHelper.FormatDepartureLabel(s.DepartureTime, s.BookingUrgency, s.Status),
                    DepartureTimeUtc = WayferTimeHelper.ToIsoUtc(s.DepartureTime),
                    BookingUrgency = s.BookingUrgency,
                    EstimatedTotalFare = s.EstimatedTotalFare,
                    SplitFare = splitFare,
                    IsHost = isHost,
                    CurrentUserHasBooked = isHost ? s.HostBooked : (myPart?.HasBooked == true),
                    CurrentUserHasBoarded = isHost ? s.HostBoarded : (myPart?.HasBoarded == true),
                    BookedCount = bookedCount,
                    BoardedCount = boardedCount,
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
                        TimeLabel = WayferTimeHelper.FormatShortTime(m.SentAt),
                        SentAtUtc = WayferTimeHelper.EnsureUtc(m.SentAt)
                    }).ToList()
                };
                await AttachSeenReceiptsAsync($"ride-{s.Id}", user.Id, dbThread.Messages);
                return View(dbThread);
            }
        }
        else if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
        {
            var otherId = id[3..].Trim();
            var otherUser = await _userManager.FindByIdAsync(otherId);
            if (otherUser != null && otherUser.Id != user.Id)
            {
                var sharedParty = await HaveSharedPartyAsync(user.Id, otherUser.Id);
                var dms = await _db.DirectMessages
                    .Include(d => d.SenderUser)
                    .Where(d => (d.SenderUserId == user.Id && d.RecipientUserId == otherUser.Id) ||
                                (d.SenderUserId == otherUser.Id && d.RecipientUserId == user.Id))
                    .OrderBy(d => d.SentAt)
                    .ToListAsync();

                var dmThread = new ChatThreadItem
                {
                    Id = $"dm-{otherUser.Id}",
                    RideSessionId = 0,
                    IsDirectMessage = true,
                    OtherUserId = otherUser.Id,
                    IsSpam = !sharedParty,
                    Title = otherUser.FullName,
                    MembersHeader = sharedParty ? "Primary • Shared Ride Party" : "Spam • No Shared Party Yet",
                    AvatarInitials = GetInitials(otherUser.FullName),
                    AvatarUrl = AvatarHelper.CleanUrl(otherUser.AvatarUrl),
                    AvatarBg = "#CA7B42",
                    PartyStatus = "Open",
                    LastActivityUtc = dms.LastOrDefault()?.SentAt ?? DateTime.UtcNow,
                    Messages = dms.Select(m => new ChatBubbleItem
                    {
                        Id = m.Id,
                        SenderId = m.SenderUserId,
                        SenderName = m.SenderUser?.FullName ?? "Wayfriend",
                        Initials = GetInitials(m.SenderUser?.FullName),
                        AvatarUrl = AvatarHelper.CleanUrl(m.SenderUser?.AvatarUrl),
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
                        TimeLabel = WayferTimeHelper.FormatShortTime(m.SentAt),
                        SentAtUtc = WayferTimeHelper.EnsureUtc(m.SentAt)
                    }).ToList()
                };
                await AttachSeenReceiptsAsync(RideHub.DmGroup(user.Id, otherUser.Id), user.Id, dmThread.Messages);
                return View(dmThread);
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
                Content = DbStringHelper.Truncate(text, 1000),
                AttachmentUrl = savedUrl,
                AttachmentType = resolvedType,
                AttachmentName = originalName == null ? null : DbStringHelper.Truncate(originalName, 150),
                ReplyToMessageId = replyToMessageId,
                ReplyToSenderName = replySender == null ? null : DbStringHelper.Truncate(replySender, 100),
                ReplyToPreview = replyPreview == null ? null : DbStringHelper.Truncate(replyPreview, 200)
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
                timeLabel = WayferTimeHelper.FormatShortTime(msg.SentAt)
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
                TimeLabel = WayferTimeHelper.FormatShortTime(msg.SentAt)
            };

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(bubble);

            return RedirectToAction(nameof(Chat), new { id });
        }

        if ((!string.IsNullOrEmpty(text) || (attachment != null && attachment.Length > 0)) &&
            !string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
        {
            var otherId = id[3..].Trim();
            var otherUser = await _userManager.FindByIdAsync(otherId);
            if (otherUser == null || otherUser.Id == user.Id) return NotFound();

            var (savedUrl, resolvedType, originalName) = await SaveChatAttachmentAsync(attachment, attachmentType);
            if (string.IsNullOrEmpty(text) && savedUrl != null)
                text = resolvedType is "audio" or "image" ? "" : (originalName ?? "Attachment");

            string? replySender = null;
            string? replyPreview = null;
            if (replyToMessageId.HasValue)
            {
                var targetMsg = await _db.DirectMessages
                    .Include(m => m.SenderUser)
                    .FirstOrDefaultAsync(m => m.Id == replyToMessageId.Value &&
                        ((m.SenderUserId == user.Id && m.RecipientUserId == otherId) ||
                         (m.SenderUserId == otherId && m.RecipientUserId == user.Id)));
                if (targetMsg != null && !targetMsg.IsUnsent)
                {
                    replySender = targetMsg.SenderUser?.FullName ?? "Wayfriend";
                    replyPreview = string.IsNullOrWhiteSpace(targetMsg.Content)
                        ? (targetMsg.AttachmentType == "image" ? "Photo" : "Attachment")
                        : (targetMsg.Content.Length > 60 ? targetMsg.Content[..60] + "..." : targetMsg.Content);
                }
            }

            var dm = new DirectMessage
            {
                SenderUserId = user.Id,
                RecipientUserId = otherUser.Id,
                Content = DbStringHelper.Truncate(text, 1000),
                AttachmentUrl = savedUrl,
                AttachmentType = resolvedType,
                AttachmentName = originalName == null ? null : DbStringHelper.Truncate(originalName, 150),
                ReplyToMessageId = replyToMessageId,
                ReplyToSenderName = replySender == null ? null : DbStringHelper.Truncate(replySender, 100),
                ReplyToPreview = replyPreview == null ? null : DbStringHelper.Truncate(replyPreview, 200)
            };
            _db.DirectMessages.Add(dm);
            await _db.SaveChangesAsync();

            var cleanInitials = GetInitials(user.FullName);
            await _hub.Clients.Group(RideHub.DmGroup(user.Id, otherUser.Id)).SendAsync("ReceiveMessage", new
            {
                id = dm.Id,
                senderUserId = user.Id,
                senderName = user.FullName,
                initials = cleanInitials,
                avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                isSystem = false,
                isUnsent = false,
                content = dm.Content,
                attachmentUrl = dm.AttachmentUrl,
                attachmentType = dm.AttachmentType,
                attachmentName = dm.AttachmentName,
                replyToMessageId = dm.ReplyToMessageId,
                replyToSenderName = dm.ReplyToSenderName,
                replyToPreview = dm.ReplyToPreview,
                reactions = new Dictionary<string, List<string>>(),
                sentAt = dm.SentAt,
                timeLabel = WayferTimeHelper.FormatShortTime(dm.SentAt)
            });

            var bubble = new ChatBubbleItem
            {
                Id = dm.Id,
                SenderId = user.Id,
                SenderName = user.FullName,
                Initials = cleanInitials,
                AvatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                Content = dm.Content,
                AttachmentUrl = dm.AttachmentUrl,
                AttachmentType = dm.AttachmentType,
                AttachmentName = dm.AttachmentName,
                ReplyToMessageId = dm.ReplyToMessageId,
                ReplyToSenderName = dm.ReplyToSenderName,
                ReplyToPreview = dm.ReplyToPreview,
                IsMine = true,
                TimeLabel = WayferTimeHelper.FormatShortTime(dm.SentAt)
            };

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(bubble);

            return RedirectToAction(nameof(Chat), new { id });
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> HaveSharedPartyAsync(string userA, string userB)
    {
        return await _db.RideSessions.AnyAsync(r =>
            (r.HostUserId == userA && r.Participants.Any(p => p.PassengerUserId == userB && p.Status != "Rejected")) ||
            (r.HostUserId == userB && r.Participants.Any(p => p.PassengerUserId == userA && p.Status != "Rejected")) ||
            (r.Participants.Any(p => p.PassengerUserId == userA && p.Status != "Rejected") &&
             r.Participants.Any(p => p.PassengerUserId == userB && p.Status != "Rejected")));
    }

    private async Task<(string? SavedUrl, string? ResolvedType, string? OriginalName)> SaveChatAttachmentAsync(IFormFile? attachment, string? attachmentType)
    {
        if (attachment == null || attachment.Length <= 0 || attachment.Length > 15 * 1024 * 1024)
            return (null, null, null);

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

        var savedUrl = $"/uploads/chat/{fileName}";
        var originalName = Path.GetFileName(attachment.FileName);
        var resolvedType = (attachmentType == "audio" || ext is ".webm" or ".ogg" or ".mp3" or ".wav" or ".m4a")
            ? "audio"
            : (attachmentType == "image" || ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif")
                ? "image"
                : "file";
        return (savedUrl, resolvedType, originalName);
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
        if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
        {
            var otherId = id[3..].Trim();
            var dm = await _db.DirectMessages.FirstOrDefaultAsync(m => m.Id == messageId && m.SenderUserId == user.Id && m.RecipientUserId == otherId);
            if (dm == null) return NotFound();

            dm.IsUnsent = true;
            dm.Content = "Message unsent";
            dm.AttachmentUrl = null;
            dm.AttachmentType = null;
            dm.AttachmentName = null;
            await _db.SaveChangesAsync();

            await _hub.Clients.Group(RideHub.DmGroup(user.Id, otherId)).SendAsync("MessageUnsent", new { messageId = dm.Id });
            return Json(new { ok = true, messageId = dm.Id });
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
        if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
        {
            var otherId = id[3..].Trim();
            var dm = await _db.DirectMessages.FirstOrDefaultAsync(m => m.Id == messageId &&
                ((m.SenderUserId == user.Id && m.RecipientUserId == otherId) ||
                 (m.SenderUserId == otherId && m.RecipientUserId == user.Id)));
            if (dm == null || dm.IsUnsent) return NotFound();

            var map = ParseReactions(dm.ReactionsJson);
            var cleanEmoji = (emoji ?? "❤️").Trim();
            if (!map.ContainsKey(cleanEmoji)) map[cleanEmoji] = new List<string>();
            if (map[cleanEmoji].Contains(user.Id))
                map[cleanEmoji].Remove(user.Id);
            else
                map[cleanEmoji].Add(user.Id);

            if (map[cleanEmoji].Count == 0) map.Remove(cleanEmoji);
            dm.ReactionsJson = JsonSerializer.Serialize(map);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group(RideHub.DmGroup(user.Id, otherId)).SendAsync("MessageReacted", new { messageId = dm.Id, reactions = map });
            return Json(new { ok = true, messageId = dm.Id, reactions = map });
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
                            _db.WalletTransactions.Add(new WalletTransaction
                            {
                                UserId = user.Id,
                                Type = "TopUp",
                                Title = "Ride Split Refund",
                                ChannelOrNote = DbStringHelper.Truncate($"Left Group Chat #{rideId}", 160),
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
                HasBooked = s.HostBooked,
                BookedAtLabel = s.HostBookedAt.HasValue ? WayferTimeHelper.FormatShortTime(s.HostBookedAt.Value) : null,
                HasBoarded = s.HostBoarded,
                BoardedAtLabel = s.HostBoardedAt.HasValue ? WayferTimeHelper.FormatShortTime(s.HostBoardedAt.Value) : null,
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
                HasBooked = p.HasBooked,
                BookedAtLabel = p.BookedAt.HasValue ? WayferTimeHelper.FormatShortTime(p.BookedAt.Value) : null,
                HasBoarded = p.HasBoarded,
                BoardedAtLabel = p.BoardedAt.HasValue ? WayferTimeHelper.FormatShortTime(p.BoardedAt.Value) : null,
                AvatarBg = colors[idx++ % colors.Length]
            });
        }

        return members;
    }

    private async Task AttachSeenReceiptsAsync(string threadKey, string currentUserId, List<ChatBubbleItem> messages)
    {
        if (messages.Count == 0) return;

        var latestId = messages.Max(m => m.Id);
        await UpsertReadReceiptAsync(threadKey, currentUserId, latestId);

        var currentUser = await _userManager.FindByIdAsync(currentUserId);
        if (currentUser != null)
        {
            await _hub.Clients.Group(threadKey).SendAsync("ThreadSeenUpdated", new
            {
                userId = currentUser.Id,
                fullName = currentUser.FullName,
                initials = GetInitials(currentUser.FullName),
                avatarUrl = AvatarHelper.CleanUrl(currentUser.AvatarUrl),
                lastReadMessageId = latestId
            });
        }

        var receipts = await _db.ThreadReadReceipts
            .Include(r => r.User)
            .Where(r => r.ThreadKey == threadKey && r.UserId != currentUserId && r.LastReadMessageId > 0)
            .ToListAsync();

        foreach (var r in receipts)
        {
            var targetBubble = messages.LastOrDefault(m => m.Id <= r.LastReadMessageId);
            if (targetBubble == null) continue;
            targetBubble.SeenBy.Add(new SeenUserInfo
            {
                UserId = r.UserId,
                FullName = r.User?.FullName ?? "Wayfriend",
                Initials = GetInitials(r.User?.FullName),
                AvatarUrl = AvatarHelper.CleanUrl(r.User?.AvatarUrl)
            });
        }
    }

    private async Task UpsertReadReceiptAsync(string threadKey, string userId, int lastReadMessageId)
    {
        if (lastReadMessageId <= 0) return;
        var existing = await _db.ThreadReadReceipts
            .FirstOrDefaultAsync(r => r.ThreadKey == threadKey && r.UserId == userId);
        if (existing == null)
        {
            _db.ThreadReadReceipts.Add(new ThreadReadReceipt
            {
                ThreadKey = threadKey,
                UserId = userId,
                LastReadMessageId = lastReadMessageId,
                ReadAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
        }
        else if (lastReadMessageId > existing.LastReadMessageId)
        {
            existing.LastReadMessageId = lastReadMessageId;
            existing.ReadAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
    }

    [HttpPost]
    public async Task<IActionResult> MarkSeen(string id, int lastMessageId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        string? threadKey = null;
        if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) && int.TryParse(id[5..], out var rideId))
            threadKey = $"ride-{rideId}";
        else if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
            threadKey = RideHub.DmGroup(user.Id, id[3..].Trim());

        if (string.IsNullOrEmpty(threadKey) || lastMessageId <= 0) return BadRequest();

        await UpsertReadReceiptAsync(threadKey, user.Id, lastMessageId);
        await _hub.Clients.Group(threadKey).SendAsync("ThreadSeenUpdated", new
        {
            userId = user.Id,
            fullName = user.FullName,
            initials = GetInitials(user.FullName),
            avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
            lastReadMessageId = lastMessageId
        });

        return Json(new { ok = true });
    }

    [HttpPost]
    public async Task<IActionResult> StartZoomCall(string id, string callType = "video")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var isVideo = !string.Equals(callType, "audio", StringComparison.OrdinalIgnoreCase);
        string? threadKey = null;
        string topic = isVideo ? "Wayfer Video Call" : "Wayfer Voice Call";

        if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("ride-", StringComparison.OrdinalIgnoreCase) && int.TryParse(id[5..], out var rideId))
        {
            var session = await _db.RideSessions.FirstOrDefaultAsync(r => r.Id == rideId);
            if (session == null) return NotFound();
            threadKey = $"ride-{rideId}";
            topic = $"Wayfer {session.PartyCode} {(isVideo ? "Video" : "Voice")} Call";
        }
        else if (!string.IsNullOrWhiteSpace(id) && id.StartsWith("dm-", StringComparison.OrdinalIgnoreCase))
        {
            var otherId = id[3..].Trim();
            threadKey = RideHub.DmGroup(user.Id, otherId);
            topic = $"Wayfer {(isVideo ? "Video" : "Voice")} Call";
        }
        else
        {
            return BadRequest();
        }

        var result = await _zoom.CreateInstantCallAsync(topic, isVideo);
        if (!result.Ok)
        {
            return Json(new
            {
                ok = false,
                configured = result.Configured,
                error = result.Error
            });
        }

        await _hub.Clients.Group(threadKey).SendAsync("ZoomCallStarted", new
        {
            callerId = user.Id,
            callerName = user.FullName,
            callType = isVideo ? "video" : "audio",
            joinUrl = result.JoinUrl,
            meetingId = result.MeetingId,
            password = result.Password
        });

        return Json(new
        {
            ok = true,
            configured = true,
            callType = isVideo ? "video" : "audio",
            joinUrl = result.JoinUrl,
            startUrl = result.StartUrl,
            meetingId = result.MeetingId,
            password = result.Password
        });
    }

    private static string GetInitials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "WF";
        var initials = string.Join("", fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
        return string.IsNullOrWhiteSpace(initials) ? "WF" : initials;
    }
}
