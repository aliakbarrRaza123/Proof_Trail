using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.Repositories;
namespace ProofTrail.ViewComponents;

public class NotificationBellViewComponent(INotificationRepository notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Content("");
        return View(await notifications.GetBellAsync(userId));
    }
}
