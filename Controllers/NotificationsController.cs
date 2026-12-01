using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.Repositories;
using ProofTrail.Services;
namespace ProofTrail.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class NotificationsController(INotificationRepository notifications, INotificationService service) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet]
    public IActionResult Bell() => ViewComponent("NotificationBell");

    [HttpPost]
    public async Task<IActionResult> MarkRead(int id)
    {
        if (id <= 0 || !await notifications.MarkReadAsync(id, UserId)) return NotFound();
        await service.PublishAsync([UserId]);
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> MarkAllRead()
    {
        await notifications.MarkAllReadAsync(UserId);
        await service.PublishAsync([UserId]);
        return NoContent();
    }
}
