using Dapper;
using ProofTrail.Data;
using ProofTrail.Models;
using ProofTrail.ViewModels;
namespace ProofTrail.Repositories;

public class NotificationRepository(SqlDatabase database, EntityMap<Notification> map)
    : Repository<Notification>(database, map), INotificationRepository
{
    public async Task<NotificationBellViewModel> GetBellAsync(string userId)
    {
        // Both queries are scoped to the authenticated recipient, never a browser-supplied ID.
        using var rows = await (await Database.OpenAsync()).QueryMultipleAsync("""
            SELECT COUNT(*) FROM dbo.Notifications WHERE UserId = @userId AND IsRead = 0;
            SELECT TOP (10) * FROM dbo.Notifications WHERE UserId = @userId
            ORDER BY IsRead, CreatedAt DESC, Id DESC;
            """, new { userId }, Database.Transaction);
        return new(await rows.ReadSingleAsync<int>(), (await rows.ReadAsync<Notification>()).ToList());
    }

    public Task<List<string>> GetAdminIdsAsync() => QueryAsync<string>("""
        SELECT ur.UserId FROM dbo.AspNetUserRoles ur
        JOIN dbo.AspNetRoles r ON r.Id = ur.RoleId WHERE r.NormalizedName = 'ADMIN'
        """);

    public async Task<bool> MarkReadAsync(int id, string userId) =>
        await ExecuteAsync("UPDATE dbo.Notifications SET IsRead = 1 WHERE Id = @id AND UserId = @userId",
            new { id, userId }) == 1;

    public async Task MarkAllReadAsync(string userId) =>
        await ExecuteAsync("UPDATE dbo.Notifications SET IsRead = 1 WHERE UserId = @userId AND IsRead = 0", new { userId });
}
