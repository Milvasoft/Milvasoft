# Milvasoft.Middlewares.Redis

Redis implementations for [Milvasoft.Middlewares](middlewares.md), shared by all servers of an application.

**Use** when the application runs on more than one server.
**Do not use** it for a single server without Redis: the in-memory implementations are in `Milvasoft.Middlewares`.

## Registration

```csharp
using Milvasoft.Caching.Builder;
using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Options;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.Middlewares.Redis;

builder.Services.AddMilvaCaching()
                .WithRedisAccessor(new RedisCachingOptions("localhost:6379") { KeyPrefix = "myapp:" });   // required, see caching-redis.md

builder.Services.AddMilvaIdempotency();
builder.Services.AddMilvaRedisIdempotencyStore();   // replaces a store registered before

builder.Services.AddMilvaSecurityStampValidation<SessionStampSource>();   // Milvasoft.Middlewares.SecurityStamp
builder.Services.AddMilvaRedisSecurityStampStore();
```

## Idempotency store

- Reserves with `SET NX PX` and a random owner token. Completing and releasing are Lua scripts that check the token, so a request whose reservation expired cannot touch the one of its successor.
- Key: `KeyPrefix` + `idempotency:` + hash. The value contains the response body as it is.

## Security stamp store

- One cache for all servers: after `InvalidateAsync` no server uses the old stamp.
- A reader that finds nothing leaves a lease with a random token and may only cache the stamp while its lease is there. The invalidation deletes the lease, so an old stamp cannot come back.
- Redis not reachable: the stamp is read from the source, the requests are still validated. `InvalidateAsync` throws, because the old stamp can still be cached for up to `CacheDuration`. Repeat it, or accept that delay.
- Key: `KeyPrefix` + `security-stamp:` + user id. The value contains the stamp, so protect Redis like the database.

## Rate limiting

A policy for the rate limiting middleware of ASP.NET Core. All servers count together.

```csharp
using Milvasoft.Middlewares.Redis;                // AddMilvaRedisRateLimiter
using Milvasoft.Middlewares.Redis.RateLimiting;   // RateLimitFailureBehavior

builder.Services.AddMilvaRedisRateLimiter("api", o =>
{
    o.PermitLimit = 100;
    o.Window = TimeSpan.FromMinutes(1);
});
builder.Services.AddMilvaRedisRateLimiter("login", o =>
{
    o.PermitLimit = 10;
    o.Window = TimeSpan.FromMinutes(5);
    o.PartitionByAddressOnly = true;
});

app.UseForwardedHeaders();        // behind a proxy, with the trusted proxies configured
app.UseMilvaExceptionHandling();
app.UseRouting();                 // before UseRateLimiter, otherwise the policies of the endpoints are not seen
app.UseAuthentication();          // before UseRateLimiter, otherwise users are counted by address
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

[HttpPost("login")]
[EnableRateLimiting("login")]     // Microsoft.AspNetCore.RateLimiting
public Task<IActionResult> Login(LoginRequest request) => ...
```

- Counted per user (tenant and user id), without a user per `Connection.RemoteIpAddress`. No request header is read.
- IPv6 addresses count per /64 network, because one subscriber can choose from all of its addresses. IPv4 mapped addresses count as IPv4.
- Over the limit: 429 with `Retry-After` and the response envelope (`TooManyRequests`). It honors `ResponseWriter` and `StatusCodeMessageKeys` of `ExceptionHandlingOptions`. Rejected requests are not counted.
- Counting and expiration are one Lua script with the clock of Redis (`TIME`), so a key never stays without expiration and the clocks of the servers do not matter. Needs Redis 5 or later.
- Key: `KeyPrefix` + `rate-limit:` + policy + hash of the caller.

| `RedisRateLimitPolicyOptions` | Default | Meaning |
|---|---|---|
| `PermitLimit`, `Window` | required | the window begins with the first request |
| `FailureBehavior` | `UseLocalLimit` | while Redis cannot be reached: `UseLocalLimit` counts in the memory of each server, `Allow` lets everything pass, `Reject` answers 503 `RateLimiterUnavailable` |
| `PartitionByAddressOnly` | `false` | for login and similar endpoints |
| `Ipv6PrefixLength` | 64 | |
| `PartitionKeyResolver` | none | `Func<HttpContext, string>`: another value to count by; `null` keeps the default |
| `KeyFactory` | none | `Func<HttpContext, string>`: the whole key after `KeyPrefix`; `null` keeps the default. The options for the caller are not used then |
| `AlignWindowToClock` | `false` | windows begin at multiples of `Window`, for example with every minute, not with the first request |
| `RejectedMessageKey` | none | message key of the 429 answer of this policy |

`UseLocalLimit` is the default because the other two make a Redis failure worse: `Allow` removes the protection of a login endpoint, `Reject` stops the whole application. With n servers a client gets at most n times the limit during the failure.

`ResponseCacheControl` of `ExceptionHandlingOptions` is used for the answers too.

### To get the behaviour of the project template

Readable keys, windows that follow the clock, no limit while Redis is down, always per address on `[AllowAnonymous]` endpoints. One policy for each `[RateLimit(limit, seconds, name)]`:

```csharp
AddRateLimit("account-login", 10, 60);
AddRateLimit("account-login-refresh", 30, 60);

void AddRateLimit(string name, int limit, int windowSeconds) => builder.Services.AddMilvaRedisRateLimiter(name, options =>
{
    options.PermitLimit = limit;
    options.Window = TimeSpan.FromSeconds(windowSeconds);
    options.AlignWindowToClock = true;
    options.FailureBehavior = RateLimitFailureBehavior.Allow;
    options.KeyFactory = context =>
    {
        var isAnonymousEndpoint = context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() != null;
        var userId = isAnonymousEndpoint ? null : context.User.FindFirst("uid")?.Value;

        return string.IsNullOrWhiteSpace(userId)
            ? $"rl:{name}:ip:{context.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.1"}"
            : $"rl:{name}:u:{userId}";
    };
});

app.UseRateLimiter();                        // after UseRouting and UseAuthentication

[EnableRateLimiting("account-login")]        // instead of [RateLimit(10, 60, "account-login")]
```

`Allow` leaves the login without a limit while Redis is down, and a client with an IPv6 network has a limit for each of its addresses with this key. Keep the defaults when nothing depends on the old behaviour.

`RedisFixedWindowRateLimiter` is a `System.Threading.RateLimiting.RateLimiter` and can be used without the policy. Call `AcquireAsync`; `AttemptAcquire` cannot ask Redis and never acquires.

Pitfalls:

- A `KeyFactory` must not use a value the client can choose, such as a header: every new value is a new limit. Its key is not hashed, so user ids and addresses can be read in Redis.
- A fixed window allows up to twice the limit in a short time, at the end of one window and the beginning of the next.
- All endpoints with the same policy share one limit. Use one policy per endpoint for separate limits.
- With `GlobalLimiter` in memory, the middleware asks it twice for a request that also has a Redis policy, so it counts such requests twice.
- Users of an authentication scheme that is not the default one are known only after `UseAuthorization`. Put `UseRateLimiter` after it for them.
- Without `UseForwardedHeaders` all clients behind a proxy have the address of the proxy and share one limit.
- Users behind one NAT share the limit of the address. Do not set it too low.
- An address limit does not stop a distributed attack on one account. Count failed logins per account as well.

## Pitfalls

- Applications that share a Redis database need a `KeyPrefix` each, otherwise they share their keys.
- Use a Redis without key eviction (`maxmemory-policy noeviction`), or one that is large enough. An evicted key runs a repeated request again or resets a limit.
- While Redis is disconnected, commands are not sent and the failure option applies at once. A slow Redis is waited for up to `AsyncTimeout` of the connection.
