using Microsoft.AspNetCore.SignalR;
using ProofTrail.Hubs;
using ProofTrail.Models;
using ProofTrail.Repositories;
namespace ProofTrail.Services;

public interface INotificationService
{
    Task<List<string>> QueueForAdminsAsync(string institutionName);
    Task QueueAsync(string userId, string title, string message, string targetPath);
    Task PublishAsync(IEnumerable<string> userIds);
}

public class NotificationService(INotificationRepository notifications,
    IHubContext<NotificationHub> hub, ILogger<NotificationService> logger) : INotificationService
{
    public async Task<List<string>> QueueForAdminsAsync(string institutionName)
    {
        var ids = await notifications.GetAdminIdsAsync();
        foreach (var id in ids)
            await QueueAsync(id, "New institution application", $"{institutionName} is waiting for approval.", "/Admin/Index");
        return ids;
    }

    // Called inside the business transaction, so event and notification commit together.
    public Task QueueAsync(string userId, string title, string message, string targetPath) =>
        notifications.AddAsync(new Notification {
            UserId = userId, Title = title, Message = message, TargetPath = targetPath
        });

    // Call only AFTER commit. Delivery failure must not undo or duplicate a saved action.
    public async Task PublishAsync(IEnumerable<string> userIds)
    {
        foreach (var id in userIds.Distinct())
        {
            try { await hub.Clients.User(id).SendAsync("NotificationsChanged"); }
            catch (Exception ex) { logger.LogWarning(ex, "Live notification delivery failed; saved notification remains available."); }
        }
    }
}
