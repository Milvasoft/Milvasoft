# Milvasoft.Middlewares

ASP.NET Core middlewares (exception handling, response time header), HTTP helpers and health check endpoints.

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
| `ResponseWriter` | JSON envelope | `Func<HttpContext, Response, Task>`: writes another body, for example for endpoints of a third party |
| `UnhandledExceptionMessageKey` | `UnhandledException` | localizer key of unhandled errors |
| `UnhandledExceptionFallbackMessage` | general English text | used when there is no resource |
| `StatusCodeMessageKeys` | 401, 403, 419, 429 | keys of exceptions without a message |
| `LoggedHeaders` | `Accept`, `Content-Type`, `User-Agent` and similar | values of other headers are logged as `***` |
| `SensitiveNameFragments`, `SensitiveNames` | `password`, `token`, `secret`, `code`, ... | query and route values with such names are logged as `***` |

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

## HTTP helpers

`using Milvasoft.Middlewares.Http;`

| Member | Behavior |
|---|---|
| `response.ThrowWithUnauthorized(messageKey = null)` | sets 401 and throws `MilvaUserFriendlyException`; the body is written by the exception handling middleware |
| `response.ThrowWithForbidden(messageKey = null)` | the same with 403 |
| `response.ThrowWithSessionTimeout(messageKey = null)` | the same with 419 |
| `httpContext.GetTokenFromHeader(scheme = "Bearer")` | token of the `Authorization` header of that scheme, otherwise `null`; also on `IHttpContextAccessor` |
| `httpContext.GetClientIpAddress()` | `Connection.RemoteIpAddress` (IPv4 mapped addresses as IPv4), or `null` |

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

## Logging

- One entry per failed request with status code, trace id, method, path, query string and headers: `Error` for 500 and higher, `Debug` for `MilvaUserFriendlyException`, `Warning` otherwise.
- Request bodies are not read or logged.
- A request the client aborted is logged at `Debug` and ends with 499.

## Pitfalls

- Once the response has started (streaming) it cannot be rewritten: the exception is logged and rethrown.
- Masking works on names. A sensitive value under another name, or inside a path that is not a route value, is logged: add the name to the options.
- The exception itself is logged as it is. Do not put secrets in exception messages.
- The package references `Milvasoft.Components.Rest` for the envelope.
