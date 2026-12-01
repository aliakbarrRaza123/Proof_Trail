using Microsoft.Extensions.Caching.Memory;
using ProofTrail.Repositories;
using ProofTrail.ViewModels;
namespace ProofTrail.Services;

// Singleton version marker prevents an in-flight old query repopulating a current cache key.
public sealed class DashboardCacheVersion
{
    private long _version;
    public long Current => Interlocked.Read(ref _version);
    public void Invalidate() => Interlocked.Increment(ref _version);
}

public interface IDashboardCountsService
{
    Task<UserCounts> GetAsync();
    void Invalidate();
}

public class DashboardCountsService(IUserRepository users, IMemoryCache cache,
    DashboardCacheVersion version, ILogger<DashboardCountsService> logger) : IDashboardCountsService
{
    public async Task<UserCounts> GetAsync()
    {
        var key = $"dashboard:users:{DateTime.UtcNow:yyyyMMdd}:{version.Current}";
        if (cache.TryGetValue<UserCounts>(key, out var value) && value != null)
        {
            logger.LogDebug("Dashboard counts cache hit.");
            return value;
        }
        var counts = await users.GetCountsAsync();
        cache.Set(key, counts, TimeSpan.FromSeconds(45));
        logger.LogDebug("Dashboard counts loaded from database and cached for 45 seconds.");
        return counts;
    }
    public void Invalidate() => version.Invalidate();
}
