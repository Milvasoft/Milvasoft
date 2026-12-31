# Milvasoft.Interception

Attribute-based decorators (Castle proxies) for logging, caching, response metadata and tracing. Database ones: [interception-ef.md](interception-ef.md).

**Use** for cross cutting behaviour on services and handlers resolved from DI.
**Do not use** it for static, private or non-virtual class members, or for calls a class makes on itself: those are not intercepted.

## Registration

Call it **after** the services to decorate are registered. It decorates every registration whose implementation type implements `IInterceptable` (`Milvasoft.Core.Abstractions`), and every interface of the given assembly that extends it.

```csharp
using Milvasoft.Interception.Decorator;
using Milvasoft.Core.Abstractions;
using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Interception.Interceptors.Logging;
using Milvasoft.Interception.Interceptors.Cache;
using Milvasoft.Components.Rest.MilvaResponse;

services.AddScoped<IProductService, ProductService>();

services.AddMilvaInterception(typeof(ProductService).Assembly)
        .WithLogInterceptor(options => options.AsyncLogging = true)
        .WithResponseInterceptor(options => options.TranslateResultMessages = true)
        .WithCacheInterceptor(options => options.CacheAccessorType = typeof(IRedisAccessor))
        .WithActivityInterceptor();
```

Each `With...` call also has a parameterless form. If you pass `builder.Configuration` as second argument to `AddMilvaInterception`, the parameterless form binds `Milvasoft:Interception:*`,
and only then can `PostConfigureInterceptionOptions(o => o.Cache.CacheKeyConfigurator = ...)` be used.

## Attributes

| Attribute | Effect | Needs |
|---|---|---|
| `[Log]` | logs arguments, result, duration, exception | `IMilvaLogger` registered (`AddMilvaDefaultLogger()` of [core.md](core.md) or your own) |
| `[Cache("key")]`, `[Cache("key", 60)]` | caches the return value, seconds (default 300) | `CacheAccessorType` and that accessor registered |
| `[Response]` | metadata and message translation | `WithResponseInterceptor` |
| `[ActivityStarter]`, `[ActivityStarter("name")]` | starts an `Activity` | `WithActivityInterceptor` |

Namespaces: `Milvasoft.Interception.Interceptors.Logging`, `.Cache`, `.Response`, `.ActivityScope`.
The response interceptor also runs on any decorated method that returns a response type, without the attribute.
`[LogMasked]` hides a property or parameter in logs; names containing `password`, `secret`, `token`, `otp`, `apikey` or `authorization` are masked automatically.
`IInterceptorRunner.InterceptWithLogAsync(() => ...)` logs a call to code you cannot decorate.

## Custom interceptor

```csharp
public class TimingInterceptor : IMilvaInterceptor
{
    public int InterceptionOrder { get; set; } = 10;

    public async Task OnInvoke(Call call)
    {
        await call.NextAsync();
    }
}

public class TimingAttribute() : DecorateAttribute(typeof(TimingInterceptor));
```

Register with `.WithInterceptor<TimingInterceptor>()`. Lower order runs first.

## Example

```csharp
public interface IProductService : IInterceptable
{
    Task<Response<string>> GetNameAsync(int id);
}

public class ProductService : IProductService
{
    [Log]
    [Cache("product-name", 60)]
    public Task<Response<string>> GetNameAsync(int id) => Task.FromResult(Response<string>.Success("pen"));
}
```

## Pitfalls

- Without an `IMilvaLogger`, `[Log]` does nothing. Without a working cache accessor, `[Cache]` silently does not cache; accessor errors are swallowed.
- The cache key is a hash of the key, arguments, configured headers and `CacheKeyConfigurator` output. You cannot remove an entry by the attribute's key; rely on expiry.
- The key does not include the current user or tenant. If the result depends on the caller, add that with `CacheKeyConfigurator`.
- Only successful responses are cached.
- Class (non-interface) registrations are intercepted only for `virtual` members.
- An interface extending `IInterceptable` in the assembly without a registration makes startup throw.
