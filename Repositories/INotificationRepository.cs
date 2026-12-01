using ProofTrail.Models;
using ProofTrail.ViewModels;
namespace ProofTrail.Repositories;

public interface INotificationRepository : IRepository<Notification>
{
    Task<NotificationBellViewModel> GetBellAsync(string userId);
    Task<List<string>> GetAdminIdsAsync();
    Task<bool> MarkReadAsync(int id, string userId);
    Task MarkAllReadAsync(string userId);
}
