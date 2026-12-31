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

## Pitfalls

- Applications that share a Redis database need a `KeyPrefix` each, otherwise they share their keys.
- Use a Redis without key eviction (`maxmemory-policy noeviction`), or one that is large enough. An evicted key runs a repeated request again.
- While Redis is disconnected, commands are not sent and the failure option applies at once. A slow Redis is waited for up to `AsyncTimeout` of the connection.
