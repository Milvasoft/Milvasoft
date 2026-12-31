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
```

## Idempotency store

- Reserves with `SET NX PX` and a random owner token. Completing and releasing are Lua scripts that check the token, so a request whose reservation expired cannot touch the one of its successor.
- Key: `KeyPrefix` + `idempotency:` + hash. The value contains the response body as it is.

## Pitfalls

- Applications that share a Redis database need a `KeyPrefix` each, otherwise they share their keys.
- Use a Redis without key eviction (`maxmemory-policy noeviction`), or one that is large enough. An evicted key runs a repeated request again.
- While Redis is disconnected, commands are not sent and the failure option applies at once. A slow Redis is waited for up to `AsyncTimeout` of the connection.
