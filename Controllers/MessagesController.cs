using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wafer.Services;

namespace Wafer.Controllers;

[Authorize]
public class MessagesController : Controller
{
    private readonly WaferAppState _state;

    public MessagesController(WaferAppState state)
    {
        _state = state;
    }

    public IActionResult Index(string tab = "primary")
    {
        ViewBag.ActiveTab = string.Equals(tab, "spam", StringComparison.OrdinalIgnoreCase) ? "spam" : "primary";
        return View(_state.Threads);
    }

    public IActionResult Chat(string id = "jaxsjn12")
    {
        var thread = _state.Threads.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                     ?? _state.Threads.First();
        return View(thread);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Send(string id, string content)
    {
        var thread = _state.Threads.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                     ?? _state.Threads.First();

        var text = content?.Trim() ?? "";
        if (!string.IsNullOrEmpty(text))
        {
            var bubble = new ChatBubbleItem
            {
                SenderId = _state.CurrentUser.Id,
                SenderName = _state.CurrentUser.FullName,
                Initials = "PL",
                Content = text,
                IsMine = true,
                TimeLabel = DateTime.Now.ToString("h:mm tt")
            };
            thread.Messages.Add(bubble);

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
            {
                return Json(bubble);
            }
        }

        return RedirectToAction(nameof(Chat), new { id = thread.Id });
    }
}
