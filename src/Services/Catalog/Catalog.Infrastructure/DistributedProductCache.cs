using System.Text.Json;
using Catalog.Application;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
namespace Catalog.Infrastructure;

public sealed class DistributedProductCache(IDistributedCache cache, ILogger<DistributedProductCache> logger) : IProductCache
{
    private static string Key(Guid id) => $"product:v1:{id:N}";
    // Cache is best-effort; an outage never prevents Catalog's DB reads/writes.
    public async Task<ProductResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        try
        {
            var raw = await cache.GetStringAsync(Key(id), ct);
            return raw is null ? null : JsonSerializer.Deserialize<ProductResponse>(raw);
        }
        catch (Exception ex) when (ex is RedisException or JsonException or TimeoutException)
        { logger.LogWarning(ex, "Catalog cache read failed."); return null; }
    }
    public async Task PutAsync(ProductResponse p, CancellationToken ct)
    {
        try { await cache.SetStringAsync(Key(p.Id), JsonSerializer.Serialize(p),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) }, ct); }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        { logger.LogWarning(ex, "Catalog cache write failed."); }
    }
    public async Task InvalidateAsync(Guid id, CancellationToken ct)
    {
        try { await cache.RemoveAsync(Key(id), ct); }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        { logger.LogWarning(ex, "Catalog cache invalidation failed; TTL bounds staleness."); }
    }
}
