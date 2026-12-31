using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Middlewares.ExceptionHandling;
using System.Threading.RateLimiting;

namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// Writes the response of a rejected request in the response envelope. It does not throw an exception for the exception handling middleware,
/// because rejecting must stay cheap under load.
/// </summary>
internal static class RateLimitRejectionWriter
{
    private const string _tooManyRequestsKey = "TooManyRequests";
    private const string _unavailableKey = "RateLimiterUnavailable";

    internal static ValueTask WriteAsync(OnRejectedContext context, string rejectedMessageKey, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;
        var httpResponse = httpContext.Response;
        var options = httpContext.RequestServices.GetService<IOptions<ExceptionHandlingOptions>>()?.Value ?? new ExceptionHandlingOptions();
        var isUnavailable = context.Lease is RedisRateLimitLease { IsUnavailable: true };

        httpResponse.StatusCode = isUnavailable ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status429TooManyRequests;

        if (options.ResponseCacheControl != null)
            httpResponse.Headers.CacheControl = options.ResponseCacheControl;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            httpResponse.Headers.RetryAfter = HeaderUtilities.FormatNonNegativeInt64(Math.Max(1, (long)Math.Ceiling(retryAfter.TotalSeconds)));

        var key = isUnavailable ? _unavailableKey
                  : rejectedMessageKey ?? (options.StatusCodeMessageKeys.TryGetValue(httpResponse.StatusCode, out var statusKey) ? statusKey : _tooManyRequestsKey);
        var response = Response.Error(new ResponseMessage(key, Localize(httpContext, key) ?? key, MessageType.Warning));

        response.StatusCode = httpResponse.StatusCode;

        return new ValueTask(options.ResponseWriter?.Invoke(httpContext, response) ?? httpResponse.WriteAsJsonAsync(response, cancellationToken));
    }

    /// <summary>
    /// Returns the resource of the key, or null when there is none. A failure must not turn the rejection into an internal error.
    /// </summary>
    private static string Localize(HttpContext httpContext, string key)
    {
        try
        {
            var localized = httpContext.RequestServices.GetService<IMilvaLocalizer>()?[key];

            return localized?.ResourceFound == true ? localized.Value : null;
        }
        catch (Exception ex)
        {
            httpContext.RequestServices.GetService<ILogger<RedisFixedWindowRateLimiter>>()?.LogWarning(ex, "The error message with the key {MessageKey} could not be localized.", key);

            return null;
        }
    }
}
