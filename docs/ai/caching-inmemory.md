# Milvasoft.Caching.InMemory

`ICacheAccessor` over `IMemoryCache`.

**Use** for single instance apps, tests, or data that may differ per instance.
**Do not use** it when several instances must see the same value or invalidation; use [caching-redis.md](caching-redis.md).

## Registration

```csharp
using Milvasoft.Caching.Builder;
using Milvasoft.Caching.InMemory;
using Milvasoft.Caching.InMemory.Accessor;

services.AddMilvaCaching().WithInMemoryAccessor();
// or bind Milvasoft:Caching:InMemory:
services.AddMilvaCaching(configuration).WithInMemoryAccessor();
```

The parameterless form registers `IMemoryCacheAccessor` and `ICacheAccessor<MemoryCacheAccessor>` as singletons, plus `IMemoryCache`.
To use it with the cache interceptor set `CacheAccessorType = typeof(IMemoryCacheAccessor)`.

## Members

Same surface as `ICacheAccessor`: `Get<T>`, `Get(string key)`, `Get(string key, Type returnType)`, `Set(string key, object value, TimeSpan? expiration)`, `Remove`, `KeyExists`, `KeyExpire`, and the `Async` versions.

## Example

```csharp
public static async Task<string> GreetingAsync(IMemoryCacheAccessor cache)
{
    var value = await cache.GetAsync<string>("greeting");

    if (value is null)
    {
        value = "hello";
        await cache.SetAsync("greeting", value, TimeSpan.FromMinutes(5));
    }

    return value;
}
```

## Pitfalls

- Objects are stored by reference, not copied or serialized. Mutating a returned object changes the cached one.
- `Get<T>` returns null if the stored value is not a `T`.
- Every entry has `Size = 1`; a `SizeLimit` in `MemoryCacheOptions` therefore limits the entry count.
- Without expiration an entry stays until removed or evicted.
- If the configuration section is missing when binding, the accessor is still registered with defaults.
