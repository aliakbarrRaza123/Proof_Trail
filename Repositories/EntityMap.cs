using ProofTrail.Models;

namespace ProofTrail.Repositories;

// Server-owned allowlist. Request input can never select a table or column.
// Navigation properties (Institution.User) are deliberately not mapped.
public sealed record EntityMap<T>(string Table, string[] InsertColumns, string[] UpdateColumns,
    Func<T, int> GetId, Action<T, int> SetId) where T : class;

public static class EntityMaps
{
    public static readonly EntityMap<Institution> Institutions = new("dbo.Institutions",
        ["Name", "RegistrationNumber", "OfficialWebsite", "UserId", "Status", "AppliedAt"],
        ["OfficialWebsite"], x => x.Id, (x, id) => x.Id = id);
    public static readonly EntityMap<Notification> Notifications = new("dbo.Notifications",
        ["UserId", "Title", "Message", "TargetPath", "IsRead", "CreatedAt"],
        ["IsRead"], x => x.Id, (x, id) => x.Id = id);
}
