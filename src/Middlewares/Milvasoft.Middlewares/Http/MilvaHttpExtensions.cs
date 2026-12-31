using Microsoft.AspNetCore.Http;
using Milvasoft.Core.Exceptions;
using System.Diagnostics.CodeAnalysis;

namespace Milvasoft.Middlewares.Http;

/// <summary>
/// Request and response helpers.
/// </summary>
public static class MilvaHttpExtensions
{
    /// <summary>
    /// Sets the status code of the response to 401 and throws a <see cref="MilvaUserFriendlyException"/>. Nothing is written to the body,
    /// the exception handling middleware does that.
    /// </summary>
    /// <param name="response">Response of the current request.</param>
    /// <param name="messageKey">Localizer key or message of the error. When null, the exception has no message of its own.</param>
    /// <exception cref="MilvaUserFriendlyException">Always.</exception>
    [DoesNotReturn]
    public static void ThrowWithUnauthorized(this HttpResponse response, string messageKey = null)
        => Throw(response, StatusCodes.Status401Unauthorized, messageKey);

    /// <summary>
    /// Sets the status code of the response to 403 and throws a <see cref="MilvaUserFriendlyException"/>. Nothing is written to the body,
    /// the exception handling middleware does that.
    /// </summary>
    /// <param name="response">Response of the current request.</param>
    /// <param name="messageKey">Localizer key or message of the error. When null, the exception has no message of its own.</param>
    /// <exception cref="MilvaUserFriendlyException">Always.</exception>
    [DoesNotReturn]
    public static void ThrowWithForbidden(this HttpResponse response, string messageKey = null)
        => Throw(response, StatusCodes.Status403Forbidden, messageKey);

    /// <summary>
    /// Sets the status code of the response to 419 and throws a <see cref="MilvaUserFriendlyException"/>. Nothing is written to the body,
    /// the exception handling middleware does that.
    /// </summary>
    /// <param name="response">Response of the current request.</param>
    /// <param name="messageKey">Localizer key or message of the error. When null, the exception has no message of its own.</param>
    /// <exception cref="MilvaUserFriendlyException">Always.</exception>
    [DoesNotReturn]
    public static void ThrowWithSessionTimeout(this HttpResponse response, string messageKey = null)
        => Throw(response, StatusCodes.Status419AuthenticationTimeout, messageKey);

    /// <summary>
    /// Returns the token of the <c>Authorization</c> header.
    /// </summary>
    /// <param name="httpContext">Context of the request.</param>
    /// <param name="scheme">Expected authentication scheme, compared case insensitively.</param>
    /// <returns>The token, or null when the header is missing, empty or of another scheme.</returns>
    public static string GetTokenFromHeader(this HttpContext httpContext, string scheme = "Bearer")
    {
        var header = httpContext?.Request.Headers.Authorization.FirstOrDefault()?.Trim();

        if (header == null || header.Length <= scheme.Length || header[scheme.Length] != ' ' || !header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            return null;

        return header[(scheme.Length + 1)..].Trim();
    }

    /// <summary>
    /// Returns the token of the <c>Authorization</c> header of the current request.
    /// </summary>
    /// <param name="httpContextAccessor">Accessor of the current request.</param>
    /// <param name="scheme">Expected authentication scheme, compared case insensitively.</param>
    /// <returns>The token, or null when there is no request or the header is missing, empty or of another scheme.</returns>
    public static string GetTokenFromHeader(this IHttpContextAccessor httpContextAccessor, string scheme = "Bearer")
        => httpContextAccessor?.HttpContext.GetTokenFromHeader(scheme);

    /// <summary>
    /// Returns the address of the connection, <see cref="ConnectionInfo.RemoteIpAddress"/>.
    /// </summary>
    /// <remarks>
    /// Request headers such as <c>X-Forwarded-For</c> are not read. Behind a proxy, add <c>UseForwardedHeaders</c> with the trusted proxies,
    /// which sets the address of the connection.
    /// </remarks>
    /// <param name="httpContext">Context of the request.</param>
    /// <returns>The address, IPv4 mapped IPv6 addresses in IPv4 form. Null when the connection has no address.</returns>
    public static string GetClientIpAddress(this HttpContext httpContext)
    {
        var address = httpContext?.Connection.RemoteIpAddress;

        if (address == null)
            return null;

        return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
    }

    [DoesNotReturn]
    internal static void Throw(this HttpResponse response, int statusCode, string messageKey, Exception innerException = null)
    {
        if (!response.HasStarted)
            response.StatusCode = statusCode;

        throw messageKey == null ? new MilvaUserFriendlyException() : new MilvaUserFriendlyException(messageKey, innerException);
    }
}
