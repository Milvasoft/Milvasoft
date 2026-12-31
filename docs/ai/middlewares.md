# Milvasoft.Middlewares

ASP.NET Core middlewares (exception handling, response time header), idempotent actions, token revocation, HTTP helpers and health check endpoints.
The Redis implementations are in [Milvasoft.Middlewares.Redis](middlewares-redis.md).

**Use** to return every error in the response envelope without leaking its details.
**Do not use** `UseMilvaExceptionHandling` together with `UseExceptionHandler` for the same requests: pick one.

## Registration

```csharp
using Milvasoft.Middlewares;                     // AddMilvaExceptionHandling, UseMilva...
using Milvasoft.Middlewares.ExceptionHandling;   // ExceptionMapping

builder.Services.AddMilvaExceptionHandling();    // optional, only needed to change options

app.UseMilvaResponseTimeCalculator();            // X-Response-Time-ms header, also on error responses
app.UseMilvaExceptionHandling();                 // early: handles what the following middlewares throw
app.UseAuthentication();
app.UseAuthorization();
```

## What the client gets

The body is `Response` ([components-rest.md](components-rest.md)) with `isSuccess: false`, the status code and one message. `Cache-Control` is `no-store`.

| Exception | Status code | Message |
|---|---|---|
| `MilvaUserFriendlyException` | see below | localized with `IMilvaLocalizer` when registered, otherwise the text of the exception |
| `MilvaUserFriendlyException` without a message | see below | key from `StatusCodeMessageKeys` (401, 403, 419, 429), otherwise `Failed` |
| `BadHttpRequestException` | its own | as above |
| anything else | 500 | `UnhandledException`, fallback `UnhandledExceptionFallbackMessage` |

Status code of a `MilvaUserFriendlyException`: the status of the response if it is already 400 or higher; otherwise from the `MilvaException` code (`NotLoggedInUser` 401; `CannotFindEntity` 404; `AddingNewEntityWithExistsId`, `DeletingEntityWithRelations`, `AnotherLoginExists`, `CannotUpdateOrDeleteDefaultRecord` 409); otherwise 400.

Exception type, message, inner exceptions and stack trace are not written in any environment unless `IncludeExceptionDetails` is set.

## Options

| `ExceptionHandlingOptions` | Default | Meaning |
|---|---|---|
| `IncludeExceptionDetails` | `false` | adds an `ExceptionDetails` message with `exception.ToString()`; development only |
| `ExceptionResolver` | none | `Func<Exception, ExceptionMapping>`: status code and message key for your exceptions; `null` keeps the default handling |
| `ContextExceptionResolver` | none | `Func<HttpContext, Exception, ExceptionMapping>`: the same with the request, called before `ExceptionResolver` |
| `ResponseWriter` | JSON envelope | `Func<HttpContext, Response, Task>`: writes another body, for example for endpoints of a third party |
| `ResponseCacheControl` | `no-store` | `null` keeps the header the action had set; the error can then be cached and returned to others |
| `UnhandledExceptionMessageKey` | `UnhandledException` | localizer key of unhandled errors |
| `UnhandledExceptionFallbackMessage` | general English text | used when there is no resource |
| `StatusCodeMessageKeys` | 401, 403, 419, 429 | keys of exceptions without a message |
| `HandleClientAbortAsError` | `false` | logs requests the client aborted as errors (500); clients can then fill the error log |
| `RethrowWhenResponseStarted` | `true` | when off, the client cannot see that a started response is incomplete |
| `LogWriter` | none | `Action<ExceptionLogContext>`: writes your log entry instead of the default one, or none |
| `LoggedHeaders` | `Accept`, `Content-Type`, `User-Agent` and similar | values of other headers are logged as `***` |
| `LogUnlistedHeaders` | `false` | logs all headers except the ones with a sensitive name; an unknown credential header reaches the log |
| `SensitiveNameFragments`, `SensitiveNames` | `password`, `token`, `secret`, `code`, ... | query, route and header values with such names are logged as `***` |

`ExceptionMapping` also has `MessageArguments` (values for the message of `MessageKey`) and `MessageType` (otherwise warning below 500 and for user friendly exceptions, error from 500).

## Example

```csharp
builder.Services.AddMilvaExceptionHandling(options =>
{
    options.IncludeExceptionDetails = builder.Environment.IsDevelopment();

    // Unique constraint violation of the database.
    options.ExceptionResolver = exception => exception is DbUpdateException { InnerException: DbException { SqlState: "23505" } }
        ? new ExceptionMapping(StatusCodes.Status409Conflict, "DuplicateRecord")
        : null;
});
```

### To get the behaviour of the project template

Status codes come from the message key, database errors are mapped by their code, messages have no key, only server errors are logged, with the fields of the application. `ResponseStatusCodes.FromKey` and `RequestInfo` belong to the application.

```csharp
builder.Services.AddMilvaExceptionHandling(options =>
{
    options.ContextExceptionResolver = (context, exception) =>
    {
        context.Items[nameof(Exception)] = exception;

        if (exception is MilvaUserFriendlyException userFriendly)
        {
            var custom = exception.Message.StartsWith('~') ? exception.Message.Trim('~') : null;

            return context.Response.StatusCode switch
            {
                401 => new ExceptionMapping(401, custom ?? "Unauthorized"),
                403 => new ExceptionMapping(403, custom ?? "Forbidden"),
                419 => new ExceptionMapping(419, "SessionTimeout"),
                >= 400 and var statusCode => new ExceptionMapping(statusCode, exception.Message),   // set by idempotency and security stamps
                _ => new ExceptionMapping(ResponseStatusCodes.FromKey(exception.Message), exception.Message) { MessageArguments = userFriendly.ExceptionObject }
            };
        }

        return FindDbException(exception) switch
        {
            null => null,   // 500 UnhandledException
            { SqlState: "P0001" } seed when seed.Message.Contains("Seed records cannot be") => new ExceptionMapping(409, "DefaultValueCannotModify"),
            { SqlState: "23505" } => new ExceptionMapping(409, "PostgreDuplicateDataException"),
            { SqlState: "23503" } => new ExceptionMapping(409, "PostgreBasedException"),
            _ => new ExceptionMapping(500, "PostgreBasedException") { MessageType = MessageType.Warning }
        };
    };

    options.ResponseWriter = (context, response) =>
    {
        response.Messages.ForEach(m => m.Key = string.Empty);
        return context.Response.WriteAsJsonAsync(response);
    };

    options.UnhandledExceptionFallbackMessage = options.UnhandledExceptionMessageKey;
    options.ResponseCacheControl = null;
    options.HandleClientAbortAsError = true;
    options.RethrowWhenResponseStarted = false;

    // Only these headers are masked.
    options.LogUnlistedHeaders = true;
    options.SensitiveNameFragments.Clear();
    options.SensitiveNames.Clear();
    options.SensitiveNames.UnionWith(["Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie"]);

    options.LogWriter = log =>
    {
        if (log.Exception is MilvaUserFriendlyException || log.Mapping.StatusCode < 500)
            return;

        var exception = FindDbException(log.Exception) ?? log.Exception;
        var requestInfo = new RequestInfo { Method = log.HttpContext.Request.Method, Headers = log.Headers, QueryString = log.QueryString };

        log.Logger.LogError("Exception : {Message} {Path}{@RequestInfo}{Exception}", exception.Message, log.Path, requestInfo, exception.ToString());
    };
});

static DbException FindDbException(Exception exception) => exception as DbException ?? exception.InnerException as DbException;
```

`ResponseCacheControl`, `HandleClientAbortAsError`, `RethrowWhenResponseStarted` and the sensitive names are safer with their defaults. Change them only when something depends on the old behaviour.

## Idempotent actions

A repeated request (double tap, lost answer) gets the response of the first one instead of running again. MVC actions only.

```csharp
using Milvasoft.Middlewares.Idempotency;   // MilvaIdempotent, AddMilvaIdempotency
using Milvasoft.Middlewares.Redis;         // AddMilvaRedisIdempotencyStore

builder.Services.AddMilvaIdempotency();                  // options and ICurrentUser
builder.Services.AddMilvaRedisIdempotencyStore();        // more than one server, see middlewares-redis.md
// or: builder.Services.AddMilvaInMemoryIdempotencyStore();   // one server

app.UseMilvaExceptionHandling();   // writes the 4xx and 503 answers below
app.UseAuthentication();           // the key belongs to the user
app.UseAuthorization();            // UseMultiTenancy before it, when used
app.MapControllers();

[HttpPost]
[MilvaIdempotent]                  // Required = true answers a missing header with 400
public Task<IActionResult> Create(CreateOrderRequest request) => ...
```

The client creates one key per user action (a UUID) and sends it in `Idempotency-Key` with every attempt.

| Request | Answer |
|---|---|
| first with the key | runs |
| repeated after a 2xx response | same status code, body, content type and `Location`, plus `Idempotency-Replayed: true` |
| repeated while the first runs | 409 `IdempotentRequestInProgress` with `Retry-After` |
| same key, other path, query string or body | 422 `IdempotencyKeyReused` |
| repeated after an error, an exception or an envelope with `isSuccess: false` | runs again |
| key too long, empty or with characters other than visible ASCII | 400 `InvalidIdempotencyKey` |
| repeated, but the first response was larger than `MaxResponseBodySize` | 409 `IdempotentResponseNotStored`, does not run again |
| store cannot be reached | 503 `IdempotencyStoreUnavailable` with `Retry-After` |

- The stored key is a hash of user, tenant, HTTP method, route and the key of the client, so nobody gets the response of another user. The tenant is `ITenantContext`, otherwise the tenant claim.
- Authorization runs before a response is replayed.
- `Set-Cookie` is never stored.

| `IdempotencyOptions` | Default | Meaning |
|---|---|---|
| `HeaderName` | `Idempotency-Key` | |
| `MaxKeyLength` | 128 | |
| `MaxResponseBodySize` | 64 KB | |
| `ReservationDuration` | 5 minutes | a key of a crashed server is free after this time |
| `RetentionPeriod` | 24 hours | how long a response is replayed |
| `RetryAfter` | 1 second | |
| `AllowAnonymous` | `false` | anonymous requests run without protection; when on, their keys belong to the connection address |
| `StoreFailureBehavior` | `Reject` | `Proceed` runs the action without protection |
| `ScopeResolver` | none | adds a part to the key, for example the selected organization |
| `StoredHeaders` | `Location` | response headers that are replayed |
| `KeyReusedStatusCode`, `KeyReusedMessageKey` | 422, `IdempotencyKeyReused` | answer to the same key with another request |
| `InProgressStatusCode`, `InProgressMessageKey` | 409, `IdempotentRequestInProgress` | answer while the first request runs |
| `ClientKeyValidator` | none | `Func<string, bool>`: an additional check of the key; `false` is answered with 400 |
| `KeyFactory` | hash, see above | `Func<IdempotencyRequestContext, string>`: the key of the store; `null` runs the request without protection |
| `FingerprintFactory` | hash of path, query string and body | what must be equal in a repeated request |

`Reject` is the default because the client sent a key to avoid a second payment or order. A 503 has no side effect and can be repeated with the same key; running without the store could do the work twice.

A `KeyFactory` must put the user id in the key (and the tenant, when user ids are only unique within a tenant), otherwise a user gets the response of another one. What a `FingerprintFactory` leaves out is not compared: a request that differs only there gets the old response.

### To get the behaviour of the project template

One key per user for all endpoints, 409 for another body, keys in a table of the application. The table has the primary key (`UserId`, `Key`).

```csharp
builder.Services.AddMilvaCurrentUser(o => o.UserIdClaimType = "uid");   // Milvasoft.Identity.Builder
builder.Services.AddMilvaIdempotency(options =>
{
    options.MaxKeyLength = 64;
    options.ClientKeyValidator = key => key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    options.MaxResponseBodySize = 16 * 1024;
    options.ReservationDuration = TimeSpan.FromSeconds(60);
    options.KeyReusedStatusCode = StatusCodes.Status409Conflict;
    options.InProgressMessageKey = "RequestInProgress";
    options.KeyFactory = request => request.UserId == null ? null : $"{request.UserId}:{request.ClientKey}";
    options.FingerprintFactory = async (request, cancellationToken) =>
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"{request.HttpContext.Request.Method} {request.ActionDescriptor.AttributeRouteInfo?.Template}"));

        var buffer = new byte[8 * 1024];
        int read;

        while ((read = await request.HttpContext.Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
            hash.AppendData(buffer, 0, read);

        return Convert.ToHexString(hash.GetHashAndReset());
    };
});
builder.Services.AddScoped<IIdempotencyStore, DatabaseIdempotencyStore>();
```

The default fingerprint is safer, because it also compares the route values and the query string.

### A store in the database

`IIdempotencyStore` is resolved per request, so it can use a scoped `DbContext`. Reserving must be one atomic statement (PostgreSQL):

```csharp
public async Task<IdempotencyReservation> ReserveAsync(string key, string fingerprint, TimeSpan duration, CancellationToken cancellationToken = default)
{
    var (userId, clientKey) = Split(key);                                   // format of KeyFactory
    var reservation = IdempotencyReservation.Acquired(key, fingerprint);   // has a new OwnerToken

    var reserved = await _context.Database.ExecuteSqlAsync($"""
        INSERT INTO "IdempotencyKeys" AS k ("UserId", "Key", "Fingerprint", "OwnerToken", "ExpiresAt")
        VALUES ({userId}, {clientKey}, {fingerprint}, {reservation.OwnerToken}, now() + {duration})
        ON CONFLICT ("UserId", "Key") DO UPDATE
           SET "Fingerprint" = excluded."Fingerprint", "OwnerToken" = excluded."OwnerToken", "ExpiresAt" = excluded."ExpiresAt",
               "StatusCode" = NULL, "ContentType" = NULL, "Body" = NULL, "Headers" = NULL
         WHERE k."ExpiresAt" < now()
        """, cancellationToken);

    if (reserved == 1)
        return reservation;

    // Read the row: IdempotencyReservation.InProgress(key, row.Fingerprint) or .Completed(key, row.Fingerprint, response).
}
```

- `CompleteAsync` updates and `ReleaseAsync` deletes only the row with the `OwnerToken` of the reservation and without a response. Both return whether a row was changed.
- `Body` is null when the response was too large. Store that, so that a repeated request does not run again.
- Do not run the statements in the transaction of the action, and delete expired rows with a job.
- The whole store is in the tests: `DatabaseIdempotencyStoreTests`.

Pitfalls:

- `ReservationDuration` must be longer than the slowest marked action. When it ends while the action runs, a repeated request runs it again.
- Do not mark actions that return secrets (login, token refresh): the response is kept in the store as plain data.
- The whole response is buffered. Do not mark streaming actions.
- A multipart request must be repeated byte for byte. A client that creates a new boundary for the retry gets 422.
- The in-memory store does not see the requests of other servers and is empty after a restart. Its size is only limited by the keys of the retention period.
- The user id comes from `ICurrentUser`. A user without an id gets 500: set `UserIdClaimType` with `AddMilvaCurrentUser`. When the ids of two authentication schemes overlap, return the scheme from `ScopeResolver`.
- The answer is stored after the action. If the server stops between the commit of the action and the storing, the action runs again after `ReservationDuration`. Keep unique constraints for money.

## Revoking tokens with a security stamp

A JWT is valid until it expires. With a stamp in the token and in the user record, changing the record revokes all tokens of the user (password change, sign out everywhere, blocked user).

```csharp
using Milvasoft.Middlewares;                 // UseMilvaSecurityStampValidation
using Milvasoft.Middlewares.SecurityStamp;   // ISecurityStampSource, AddMilvaSecurityStampValidation

public class SessionStampSource(AppDbContext db) : ISecurityStampSource
{
    // null = unknown or blocked user: rejected. The user id is the text of the user id claim.
    public Task<string> GetSecurityStampAsync(string userId, CancellationToken cancellationToken = default)
        => int.TryParse(userId, out var id)
            ? db.Users.AsNoTracking().Where(u => u.Id == id && u.IsActive).Select(u => u.SessionStamp).FirstOrDefaultAsync(cancellationToken)
            : Task.FromResult<string>(null);
}

builder.Services.AddMilvaSecurityStampValidation<SessionStampSource>();
builder.Services.AddMilvaRedisSecurityStampStore();   // more than one server, see middlewares-redis.md

app.UseMilvaExceptionHandling();         // first: writes the 401 and 503 answers
app.UseAuthentication();
app.UseAuthorization();
app.UseMilvaSecurityStampValidation();   // after both, before the endpoints
app.MapControllers();
```

Put the value of `SessionStamp` in the `security_stamp` claim when the token is created. To revoke:

```csharp
user.SessionStamp = UserSecurityStamp.NewStamp();
await db.SaveChangesAsync(ct);
await securityStampStore.InvalidateAsync(user.Id.ToString(), ct);   // ISecurityStampStore, after the commit
```

| Request | Answer |
|---|---|
| no authenticated user | passes, authorization decides |
| stamp is the current one | passes |
| other stamp, no stamp claim, no user id, unknown user or user without a stamp | 401 |
| the source throws or times out | 503 `SessionValidationUnavailable`, never accepted |

| `SecurityStampOptions` | Default | Meaning |
|---|---|---|
| `StampClaimType` | `security_stamp` | |
| `CacheDuration` | 30 seconds | `TimeSpan.Zero` reads the source for every request |
| `RejectMissingStamp` | `true` | when off, tokens without the claim pass and cannot be revoked; for the time until old tokens have expired |
| `IsExempt` | none | authenticated requests that are not checked, for example an API key scheme |
| `RethrowStoreExceptions` | `false` | the exception of a failed store goes to the exception handling, which chooses the status code (500, or the one of `ExceptionResolver`); the request is still rejected |

The store is only created for requests whose stamp is compared, not for anonymous ones.

**The cache duration is the revocation delay on several servers.** The default cache is in the memory of each server. `InvalidateAsync` drops the stamp at once, but only on the server that runs it; the other servers accept a revoked token for up to `CacheDuration`. Use the Redis store, a shorter duration or `TimeSpan.Zero` when that is too long.

A stamp that is being read while `InvalidateAsync` runs is not put in the cache, it is read again.

### Own store, and the behaviour of the project template

`AddMilvaSecurityStampValidationWithStore<TStore>()` uses the store of the application. It needs no `ISecurityStampSource`, replaces a store registered before and never adds the in-memory one. The store does its own caching; `CacheDuration` is not used.

```csharp
builder.Services.AddMilvaCurrentUser(o => o.UserIdClaimType = "uid");   // Milvasoft.Identity.Builder
builder.Services.AddMilvaSecurityStampValidationWithStore<SecurityStampStore>(o =>
{
    o.StampClaimType = "sstamp";
    o.RethrowStoreExceptions = true;   // a failed store is answered like any other exception, not with 503
});

app.UseAuthentication();
app.UseMilvaSecurityStampValidation();   // the template has it before the authorization, which is enough with one authentication scheme
app.UseAuthorization();

// Milvasoft.Middlewares.SecurityStamp.ISecurityStampStore, in the store of the application
public Task<string> GetAsync(string userId, CancellationToken cancellationToken = default)
    => int.TryParse(userId, out var id) ? GetCurrentAsync(id, cancellationToken) : Task.FromResult<string>(null);   // null is answered with 401

public async Task InvalidateAsync(string userId, CancellationToken cancellationToken = default)
{
    // Must throw when the old stamp may still be cached, otherwise revoked tokens are accepted unnoticed.
    if (int.TryParse(userId, out var id) && !await TryRemoveCacheAsync(id))
        throw new InvalidOperationException("The cached security stamp could not be removed.");
}
```

Pitfalls:

- Call `InvalidateAsync` after the commit. Before it, another request reads the old stamp again and caches it. If the call is forgotten or throws, old tokens work for up to `CacheDuration`.
- Do not put `MilvaUser.SecurityStamp` in the token, it must not reach clients. Use a separate random column.
- The source must read the primary database. A replica that lags returns the old stamp after the invalidation.
- Before `UseAuthorization`, users of schemes other than the default one are not authenticated yet and would pass unchecked.
- An endpoint that ends the pipeline before the middleware is not checked.
- A client that sends its revoked token to the login endpoint gets 401 there too. Exempt the endpoint with `IsExempt`, for example `context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() != null`. Such endpoints must not trust `ICurrentUser` then.
- Open connections (SignalR, WebSocket) are checked only when they are opened. Close them yourself.
- The refresh endpoint must compare the stamp as well, otherwise a refresh token creates a new valid access token.

## HTTP helpers

`using Milvasoft.Middlewares.Http;`

| Member | Behavior |
|---|---|
| `response.ThrowWithUnauthorized(messageKey = null)` | sets 401 and throws `MilvaUserFriendlyException`; the body is written by the exception handling middleware |
| `response.ThrowWithForbidden(messageKey = null)` | the same with 403 |
| `response.ThrowWithSessionTimeout(messageKey = null)` | the same with 419 |
| `httpContext.GetTokenFromHeader(scheme = "Bearer")` | token of the `Authorization` header of that scheme, otherwise `null`; also on `IHttpContextAccessor` |
| `httpContext.GetTokenFromHeader(allowMissingScheme: true)` | also accepts a header that is only the token; other schemes still return `null`. The value can be any credential, validate it |
| `httpContext.GetClientIpAddress()` | `Connection.RemoteIpAddress` (IPv4 mapped addresses as IPv4), or `null` |
| `httpContext.GetClientIpAddress(alwaysMapToIPv4: true)` | every address in IPv4 form (`::1` is `0.0.0.1`); different IPv6 clients can get the same text |

The last form of both helpers is the behaviour of the project template.

`GetClientIpAddress` reads no request header. Behind a proxy, configure `UseForwardedHeaders` with the trusted proxies; it sets the connection address.

## Health checks

```csharp
using Milvasoft.Middlewares.HealthChecks;

builder.Services.AddHealthChecks()
       .AddMilvaReadinessCheck("database", (services, ct) => services.GetRequiredService<AppDbContext>().Database.CanConnectAsync(ct))
       .AddMilvaReadinessCheck("redis", async (services, _) =>
       {
           await services.GetRequiredService<IRedisAccessor>().GetDatabase().PingAsync();
           return true;
       }, timeout: TimeSpan.FromSeconds(2));

app.MapMilvaHealthChecks();   // GET /health/live and /health/ready
```

- Liveness runs no check. Readiness runs the checks tagged `ready`; your own `IHealthCheck`s need that tag (`AddCheck<MyCheck>("name", tags: ["ready"])`).
- A probe is unhealthy when it returns false, throws or exceeds its timeout (5 s by default). It gets the services of its own scope. The package has no database or Redis dependency.
- Body: `{"status":"Healthy","durationMs":12,"checks":{"database":{"status":"Healthy"}}}`. Exception messages and check data are never written.
- Healthy 200, degraded and unhealthy 503.

| `MilvaHealthCheckOptions` | Default |
|---|---|
| `LivenessPath`, `ReadinessPath` | `/health/live`, `/health/ready` |
| `ReadinessTag` | `ready` |
| `IncludeDescriptions` | `false`; descriptions of checks that threw are never written |
| `AllowAnonymous` | `true`; turn off to call `RequireAuthorization()` on the returned group |
| `DegradedStatusCode` | `503` |
| `LivenessResponseWriter`, `ReadinessResponseWriter` | none; `Func<HttpContext, HealthReport, Task>` writes the body instead of the default one |

A response writer decides what callers see: `IncludeDescriptions` is not applied and the report contains exceptions and check data. Do not write those to an anonymous endpoint.

To get the endpoints of the project template, call it on a route group with the version:

```csharp
app.MapGroup("api/v1.0").MapMilvaHealthChecks(options =>
{
    options.LivenessPath = "healthcheck";
    options.ReadinessPath = "healthcheck/ready";
    options.LivenessResponseWriter = (context, _) => context.Response.WriteAsync("Ok");
    options.ReadinessResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
    {
        Status = report.Status.ToString(),
        DurationMs = (long)report.TotalDuration.TotalMilliseconds,
        Checks = report.Entries.ToDictionary(e => e.Key, e => new { Status = e.Value.Status.ToString(), e.Value.Description })
    });
})
.WithMetadata(new HttpMethodMetadata(["GET"]));   // health endpoints answer every method otherwise
```

The checks must catch their exceptions and return a safe description. The description of a check that throws is the message of the exception.

## Logging

- One entry per failed request with status code, trace id, method, path, query string and headers: `Error` for 500 and higher, `Debug` for `MilvaUserFriendlyException`, `Warning` otherwise.
- Request bodies are not read or logged. `LogWriter` gets the `HttpContext`, so an application that buffers the body can add its own masked fields.
- `ExceptionLogContext.Headers`, `Path` and `QueryString` are masked, `HttpContext.Request` is not.
- When `LogWriter` throws, the default entry is written.
- A request the client aborted is logged at `Debug` and ends with 499.

## Pitfalls

- Once the response has started (streaming) it cannot be rewritten: the exception is logged and rethrown.
- Masking works on names. A sensitive value under another name, or inside a path that is not a route value, is logged: add the name to the options.
- The exception itself is logged as it is. Do not put secrets in exception messages.
- The package references `Milvasoft.Components.Rest` for the envelope, `Milvasoft.Identity` for `ICurrentUser` and `Milvasoft.MultiTenancy` for `ITenantContext`. It has no Redis dependency.
