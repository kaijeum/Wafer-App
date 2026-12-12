using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;

namespace Wafer.Controllers;

[Authorize]
public class WalletController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public WalletController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index(string filter = "all")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var txQuery = _db.WalletTransactions.Where(t => t.UserId == user.Id);
        if (string.Equals(filter, "topup", StringComparison.OrdinalIgnoreCase))
            txQuery = txQuery.Where(t => t.Type == "TopUp");
        else if (string.Equals(filter, "rides", StringComparison.OrdinalIgnoreCase))
            txQuery = txQuery.Where(t => t.Type == "RideSplit");
        else if (string.Equals(filter, "transfers", StringComparison.OrdinalIgnoreCase))
            txQuery = txQuery.Where(t => t.Type == "TransferOut" || t.Type == "TransferIn");

        var transactions = await txQuery
            .OrderByDescending(t => t.CreatedAt)
            .Take(30)
            .ToListAsync();

        var recipients = await _userManager.Users
            .Where(u => u.Id != user.Id)
            .OrderBy(u => u.FullName)
            .Take(10)
            .ToListAsync();

        ViewBag.Filter = filter;
        ViewBag.Transactions = transactions;
        ViewBag.Recipients = recipients;
        ViewBag.TotalSpentOnRides = await _db.WalletTransactions
            .Where(t => t.UserId == user.Id && t.Type == "RideSplit")
            .SumAsync(t => (decimal?)(-t.Amount)) ?? 0m;

        return View(user);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TopUp(decimal amount, string channel = "GCash")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (amount < 50m || amount > 20000m)
        {
            TempData["ToastMessage"] = "Load amount must be between ₱50 and ₱20,000.";
            return RedirectToAction(nameof(Index));
        }

        user.WalletBalance += amount;
        await _userManager.UpdateAsync(user);

        _db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = user.Id,
            Type = "TopUp",
            Title = $"Loaded via {channel}",
            ChannelOrNote = "Instant Cash-In",
            ReferenceCode = $"WF-TOP-{Random.Shared.Next(1000, 9999)}",
            Amount = amount,
            BalanceAfter = user.WalletBalance
        });
        await _db.SaveChangesAsync();

        TempData["ToastMessage"] = $"Loaded ₱{amount:N2} via {channel}!";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendMoney(string recipientId, decimal amount, string? note = null)
    {
        var sender = await _userManager.GetUserAsync(User);
        if (sender == null) return RedirectToAction("Login", "Account");

        if (amount <= 0m || amount > sender.WalletBalance)
        {
            TempData["ToastMessage"] = "Insufficient Wayfer Wallet balance.";
            return RedirectToAction(nameof(Index));
        }

        var recipient = await _userManager.FindByIdAsync(recipientId);
        if (recipient == null || recipient.Id == sender.Id)
        {
            TempData["ToastMessage"] = "Please select a valid Wayfriend recipient.";
            return RedirectToAction(nameof(Index));
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? "Fare split transfer" : note.Trim();
        var refCode = $"WF-PAY-{Random.Shared.Next(1000, 9999)}";

        sender.WalletBalance -= amount;
        recipient.WalletBalance += amount;
        await _userManager.UpdateAsync(sender);
        await _userManager.UpdateAsync(recipient);

        _db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = sender.Id,
            Type = "TransferOut",
            Title = $"Sent to {recipient.FullName}",
            ChannelOrNote = cleanNote,
            ReferenceCode = refCode,
            Amount = -amount,
            BalanceAfter = sender.WalletBalance
        });
        _db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = recipient.Id,
            Type = "TransferIn",
            Title = $"Received from {sender.FullName}",
            ChannelOrNote = cleanNote,
            ReferenceCode = refCode,
            Amount = amount,
            BalanceAfter = recipient.WalletBalance
        });
        await _db.SaveChangesAsync();

        TempData["ToastMessage"] = $"Sent ₱{amount:N2} to {recipient.FullName}!";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAutoPay()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        user.AutoPaySplits = !user.AutoPaySplits;
        await _userManager.UpdateAsync(user);

        TempData["ToastMessage"] = user.AutoPaySplits
            ? "Auto-pay ride splits enabled"
            : "Auto-pay ride splits paused";
        return RedirectToAction(nameof(Index));
    }
}
