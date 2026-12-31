# Milvasoft.Caching.Redis

`ICacheAccessor` over StackExchange.Redis with JSON serialization.

**Use** for shared caches across instances, and as the accessor of the cache interceptor.
**Do not use** it expecting distributed locks, use `GetDatabase()` for those. Rate limiting is in [Milvasoft.Middlewares.Redis](middlewares-redis.md).

## Registration

```csharp
using Milvasoft.Caching.Builder;
using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Options;
using Milvasoft.Caching.Redis.Accessor;

services.AddMilvaCaching()
        .WithRedisAccessor(new RedisCachingOptions("localhost:6379"));

// or bind Milvasoft:Caching:Redis (ConnectionString):
services.AddMilvaCaching(configuration).WithRedisAccessor();
```

Registers `IRedisAccessor`, `ICacheAccessor<RedisAccessor>` (singletons by default) and `IConnectionMultiplexer`.
An `IConnectionMultiplexer` already in the container is reused. Inject `IRedisAccessor` from `Milvasoft.Caching.Redis.Accessor`.

## Key prefix

```csharp
services.AddMilvaCaching()
        .WithRedisAccessor(new RedisCachingOptions("localhost:6379") { KeyPrefix = "myapp:" });
// or Milvasoft:Caching:Redis:KeyPrefix
```

- Every key the accessor and `GetDatabase()` read, write, expire or delete gets the prefix; pass keys without it. Include the separator. Empty by default.
- The cache interceptor, `CachedTenantStore` and Redis localization go through the accessor, so their keys get it too.
- With a prefix, `PurgeAsync`, `FlushDatabaseAsync` and `Purge` scan for the prefix and delete only those keys (admin mode not needed).
- `GetServer()` commands and pub/sub channels do not apply the prefix.
- Setting it on a running application makes the existing unprefixed keys invisible.

## Members

- `Task<T> GetAsync<T>(string key) where T : class`, `Task<string> GetAsync(string key)`, `Task<object> GetAsync(string key, Type returnType)`
- `Task<bool> SetAsync(string key, object value)`, `SetAsync(string key, object value, TimeSpan? expiration)`
- `Task<bool> RemoveAsync(string key)`, `Task<long> RemoveAsync(IEnumerable<string> keys)`
- `Task<bool> KeyExistsAsync(string key)`, `KeyExpireAsync(string key, TimeSpan expiration)`
- Sync versions: `Get`, `Set`, `Remove`, `KeyExists`, `KeyExpire`; `bool IsConnected()`
- `IDatabase GetDatabase(int db = -1, object asyncState = null)`, `IServer GetServer(EndPoint endpoint, object asyncState = null)`
- `PerformRedisActionAsync(Func<Task> action, string userFriendlyMessageLocalizerKey)`: connection errors become `MilvaUserFriendlyException`.
- `PurgeAsync()`: flushes the whole database, or deletes the keys of the prefix.

## Example

```csharp
public class Profile
{
    public string Name { get; set; }
}

public static async Task<Profile> LoadAsync(IRedisAccessor cache, int id)
{
    var key = $"myapp:profile:{id}";

    var profile = await cache.GetAsync<Profile>(key);

    if (profile is not null)
        return profile;

    profile = new Profile { Name = "Ada" };

    await cache.SetAsync(key, profile, TimeSpan.FromMinutes(10));

    return profile;
}
```

## Pitfalls

- Values are serialized with Newtonsoft.Json (`SetAsync(key, "text")` stores a quoted JSON string; read it with `GetAsync<string>`, not `GetAsync(key)`).
- Expiration must be positive. Without one the key lives forever.
- Applications sharing a Redis database need a `KeyPrefix` each.
- Registration connects immediately; a failed connection does not throw (`AbortOnConnectFail` is forced to false).
- If the `Milvasoft:Caching:Redis` section is missing, nothing is registered and no error is raised.
- Without a prefix, `PurgeAsync` and `FlushDatabaseAsync` delete every key in the database, not only yours.
