using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Exceptions;
using Milvasoft.Identity.Accessor;
using Milvasoft.Middlewares.Http;
using Milvasoft.Middlewares.Internal;
using System.Buffers;

namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// Filter of <see cref="MilvaIdempotentAttribute"/>. It is a resource filter: it runs after authorization, so a stored response is only
/// returned to a user who may still call the action, and before model binding, so the raw body can be hashed.
/// </summary>
internal sealed class IdempotencyFilter(bool required,
                                        IIdempotencyStore store,
                                        ICurrentUser currentUser,
                                        IdempotencyOptions options,
                                        ILogger logger) : IAsyncResourceFilter
{
    private const string _replayedHeaderName = "Idempotency-Replayed";
    private const int _bodyBufferSize = 16 * 1024;

    private readonly bool _required = required;
    private readonly IIdempotencyStore _store = store;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IdempotencyOptions _options = options;
    private readonly ILogger _logger = logger;

    /// <inheritdoc/>
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var clientKey = _currentUser.IsAuthenticated || _options.AllowAnonymous ? GetClientKey(httpContext) : null;

        if (clientKey == null)
        {
            await next();
            return;
        }

        var requestContext = new IdempotencyRequestContext
        {
            HttpContext = httpContext,
            ActionDescriptor = context.ActionDescriptor,
            UserId = _currentUser.IsAuthenticated && !string.IsNullOrWhiteSpace(_currentUser.UserId) ? _currentUser.UserId : null,
            ClientKey = clientKey
        };

        var key = _options.KeyFactory == null ? CreateKey(context, clientKey) : _options.KeyFactory(requestContext);

        // Only a key factory returns null.
        if (key == null)
        {
            await next();
            return;
        }

        var fingerprint = await CreateFingerprintAsync(requestContext);
        var reservation = await ReserveAsync(httpContext, key, fingerprint);

        if (reservation == null)
        {
            await next();
            return;
        }

        if (reservation.State == IdempotencyReservationState.Acquired)
        {
            await ExecuteAsync(httpContext, next, reservation);
            return;
        }

        if (!string.Equals(reservation.Fingerprint, fingerprint, StringComparison.Ordinal))
            httpContext.Response.Throw(_options.KeyReusedStatusCode, _options.KeyReusedMessageKey);

        if (reservation.State == IdempotencyReservationState.InProgress)
        {
            SetRetryAfter(httpContext);
            httpContext.Response.Throw(_options.InProgressStatusCode, _options.InProgressMessageKey);
        }

        if (reservation.Response.Body == null)
            httpContext.Response.Throw(StatusCodes.Status409Conflict, IdempotencyMessageKeys.ResponseNotStored);

        context.Result = new ReplayResult(reservation.Response);
    }

    /// <summary>
    /// Returns the key the client sent, or null when there is none and it is not required.
    /// </summary>
    private string GetClientKey(HttpContext httpContext)
    {
        if (!httpContext.Request.Headers.TryGetValue(_options.HeaderName, out var values) && !_required)
            return null;

        var key = values.Count == 1 ? values[0] : null;

        // The key is only hashed by default, so every visible ASCII character is accepted.
        if (string.IsNullOrEmpty(key)
            || key.Length > _options.MaxKeyLength
            || key.AsSpan().ContainsAnyExceptInRange('!', '~')
            || _options.ClientKeyValidator?.Invoke(key) == false)
            httpContext.Response.Throw(StatusCodes.Status400BadRequest, IdempotencyMessageKeys.InvalidKey);

        return key;
    }

    private string CreateKey(ResourceExecutingContext context, string clientKey)
    {
        var httpContext = context.HttpContext;
        var isAuthenticated = _currentUser.IsAuthenticated;
        var caller = isAuthenticated ? _currentUser.UserId : httpContext.GetClientIpAddress();

        // Without an id all such users would share their keys and could get the responses of each other.
        if (isAuthenticated && string.IsNullOrWhiteSpace(caller))
            throw new MilvaDeveloperException($"The authenticated user has no id, so the idempotency key cannot be bound to the user. Check {nameof(CurrentUserOptions)}.{nameof(CurrentUserOptions.UserIdClaimType)}.");

        using var hash = new FieldHasher();

        hash.Append(isAuthenticated ? "user" : "address");
        hash.Append(caller);
        hash.Append(CallerTenant.GetId(httpContext, _currentUser));
        hash.Append(_options.ScopeResolver?.Invoke(httpContext));
        hash.Append(httpContext.Request.Method.ToUpperInvariant());
        hash.Append(context.ActionDescriptor.AttributeRouteInfo?.Template);

        // Area, controller and action: with conventional routing all actions share one template.
        foreach (var (name, value) in context.ActionDescriptor.RouteValues.OrderBy(v => v.Key, StringComparer.Ordinal))
        {
            hash.Append(name);
            hash.Append(value);
        }

        hash.Append(clientKey);

        return hash.GetHash();
    }

    private async Task<string> CreateFingerprintAsync(IdempotencyRequestContext context)
    {
        var request = context.HttpContext.Request;

        request.EnableBuffering();

        var fingerprint = _options.FingerprintFactory == null
            ? await HashRequestAsync(request)
            : await _options.FingerprintFactory(context, context.HttpContext.RequestAborted);

        request.Body.Position = 0;

        return fingerprint;
    }

    /// <summary>
    /// Hashes the path, which contains the route values, the query string and the whole body.
    /// </summary>
    private static async Task<string> HashRequestAsync(HttpRequest request)
    {
        using var hash = new FieldHasher();

        hash.Append($"{request.PathBase.Value}{request.Path.Value}");
        hash.Append(request.QueryString.Value);

        // The body is always read. A request without Content-Length can have one, with HTTP/2 also without Transfer-Encoding.
        var buffer = ArrayPool<byte>.Shared.Rent(_bodyBufferSize);

        try
        {
            int read;

            while ((read = await request.Body.ReadAsync(buffer.AsMemory(), request.HttpContext.RequestAborted)) > 0)
                hash.AppendRaw(buffer.AsSpan(0, read));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return hash.GetHash();
    }

    /// <summary>
    /// Returns the reservation, or null when the store failed and the request must run without protection.
    /// </summary>
    private async Task<IdempotencyReservation> ReserveAsync(HttpContext httpContext, string key, string fingerprint)
    {
        try
        {
            return await _store.ReserveAsync(key, fingerprint, _options.ReservationDuration, httpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !httpContext.RequestAborted.IsCancellationRequested)
        {
            if (_options.StoreFailureBehavior == IdempotencyStoreFailureBehavior.Proceed)
            {
                _logger.LogWarning(ex, "The idempotency store failed, the request runs without protection against repetition.");

                return null;
            }

            _logger.LogError(ex, "The idempotency store failed, the request is rejected.");

            SetRetryAfter(httpContext);
            httpContext.Response.Throw(StatusCodes.Status503ServiceUnavailable, IdempotencyMessageKeys.StoreUnavailable, ex);

            return null;
        }
    }

    private async Task ExecuteAsync(HttpContext httpContext, ResourceExecutionDelegate next, IdempotencyReservation reservation)
    {
        var originalBody = httpContext.Features.GetRequiredFeature<IHttpResponseBodyFeature>();

        // The response is sent after the key is completed. Otherwise a client that disconnects while it is sent would look like a failure
        // and the action would run again. Larger bodies are buffered in a temporary file.
        await using var buffer = new FileBufferingWriteStream();

        IdempotentResponse response = null;
        var isFaulted = true;

        try
        {
            var bufferedBody = new StreamResponseBodyFeature(buffer, originalBody);

            httpContext.Features.Set<IHttpResponseBodyFeature>(bufferedBody);

            var executed = await next();

            await bufferedBody.CompleteAsync();

            isFaulted = executed.Exception != null && !executed.ExceptionHandled;

            if (!isFaulted && IsSuccessful(httpContext.Response, executed.Result))
                response = await CreateResponseAsync(httpContext.Response, buffer);
        }
        finally
        {
            httpContext.Features.Set(originalBody);

            if (response == null)
                await ReleaseAsync(reservation);
        }

        // MVC throws the exception again and the exception handling middleware writes the response.
        if (isFaulted)
            return;

        if (response != null)
            await CompleteAsync(reservation, response);

        if (response?.Body == null)
            await buffer.DrainBufferAsync(originalBody.Stream, httpContext.RequestAborted);
        else if (response.Body.Length > 0)
            await originalBody.Stream.WriteAsync(response.Body, httpContext.RequestAborted);
    }

    private static bool IsSuccessful(HttpResponse response, IActionResult result)
    {
        if (response.StatusCode is < StatusCodes.Status200OK or >= StatusCodes.Status300MultipleChoices)
            return false;

        var value = result switch
        {
            ObjectResult objectResult => objectResult.Value,
            JsonResult jsonResult => jsonResult.Value,
            _ => null
        };

        return value is not IResponse { IsSuccess: false };
    }

    private async Task<IdempotentResponse> CreateResponseAsync(HttpResponse response, FileBufferingWriteStream buffer)
    {
        byte[] body = null;

        if (buffer.Length <= _options.MaxResponseBodySize)
        {
            using var content = new MemoryStream();

            await buffer.DrainBufferAsync(content);

            body = content.ToArray();
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in _options.StoredHeaders)
            if (!string.Equals(name, HeaderNames.SetCookie, StringComparison.OrdinalIgnoreCase) && response.Headers.TryGetValue(name, out var value))
                headers[name] = value.ToString();

        return new IdempotentResponse { StatusCode = response.StatusCode, ContentType = response.ContentType, Body = body, Headers = headers };
    }

    // The request token is not used from here on: the key must be settled also when the client has disconnected.
    private async Task CompleteAsync(IdempotencyReservation reservation, IdempotentResponse response)
    {
        try
        {
            if (!await _store.CompleteAsync(reservation, response, _options.RetentionPeriod, CancellationToken.None))
                _logger.LogWarning("The reservation of an idempotent request expired before the request completed. {Option} must be longer than the slowest action.", nameof(IdempotencyOptions.ReservationDuration));
        }
        catch (Exception ex)
        {
            // The action has run, so its response is returned. The key stays reserved until the reservation expires.
            _logger.LogError(ex, "The response of an idempotent request could not be stored.");
        }
    }

    private async Task ReleaseAsync(IdempotencyReservation reservation)
    {
        try
        {
            await _store.ReleaseAsync(reservation, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The reservation of a failed idempotent request could not be released, it is dropped when it expires.");
        }
    }

    private void SetRetryAfter(HttpContext httpContext)
        => httpContext.Response.Headers.RetryAfter = HeaderUtilities.FormatNonNegativeInt64((long)Math.Ceiling(_options.RetryAfter.TotalSeconds));

    private sealed class ReplayResult(IdempotentResponse response) : IActionResult
    {
        private readonly IdempotentResponse _response = response;

        public async Task ExecuteResultAsync(ActionContext context)
        {
            var httpResponse = context.HttpContext.Response;

            httpResponse.StatusCode = _response.StatusCode;
            httpResponse.Headers[_replayedHeaderName] = "true";

            foreach (var (name, value) in _response.Headers)
                httpResponse.Headers[name] = value;

            if (_response.ContentType != null)
                httpResponse.ContentType = _response.ContentType;

            if (_response.Body.Length > 0)
            {
                httpResponse.ContentLength = _response.Body.Length;

                await httpResponse.Body.WriteAsync(_response.Body, context.HttpContext.RequestAborted);
            }
        }
    }
}
