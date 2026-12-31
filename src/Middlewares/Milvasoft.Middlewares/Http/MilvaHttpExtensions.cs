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
    /// Returns the token of the <c>Authorization</c> header, on request also when the client sent it without a scheme.
    /// </summary>
    /// <param name="httpContext">Context of the request.</param>
    /// <param name="allowMissingScheme">
    /// Accepts a header that is only the token, <c>Authorization: abc</c>. The scheme is then not checked, so the value can be any
    /// credential a client put there. Validate it before it is trusted. A header of another scheme is still not accepted.
    /// </param>
    /// <param name="scheme">Expected authentication scheme, compared case insensitively.</param>
    /// <returns>The token, or null when the header is missing, empty or of another scheme.</returns>
    public static string GetTokenFromHeader(this HttpContext httpContext, bool allowMissingScheme, string scheme = "Bearer")
    {
        var token = httpContext.GetTokenFromHeader(scheme);

        if (token != null || !allowMissingScheme)
            return token;

        var header = httpContext?.Request.Headers.Authorization.FirstOrDefault()?.Trim();

        // A value with a space is a scheme and its credentials.
        return string.IsNullOrEmpty(header) || header.Contains(' ') || header.Equals(scheme, StringComparison.OrdinalIgnoreCase) ? null : header;
    }

    /// <summary>
    /// Returns the token of the <c>Authorization</c> header of the current request, on request also when the client sent it without a scheme.
    /// </summary>
    /// <param name="httpContextAccessor">Accessor of the current request.</param>
    /// <param name="allowMissingScheme">
    /// Accepts a header that is only the token, <c>Authorization: abc</c>. The scheme is then not checked, so the value can be any
    /// credential a client put there. Validate it before it is trusted. A header of another scheme is still not accepted.
    /// </param>
    /// <param name="scheme">Expected authentication scheme, compared case insensitively.</param>
    /// <returns>The token, or null when there is no request or the header is missing, empty or of another scheme.</returns>
    public static string GetTokenFromHeader(this IHttpContextAccessor httpContextAccessor, bool allowMissingScheme, string scheme = "Bearer")
        => httpContextAccessor?.HttpContext.GetTokenFromHeader(allowMissingScheme, scheme);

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

    /// <summary>
    /// Returns the address of the connection, on request always in IPv4 form. See <see cref="GetClientIpAddress(HttpContext)"/>.
    /// </summary>
    /// <param name="httpContext">Context of the request.</param>
    /// <param name="alwaysMapToIPv4">
    /// Converts every IPv6 address to IPv4, for columns and formats that only hold IPv4. Only the last 32 bits of a real IPv6 address are
    /// kept (<c>::1</c> becomes <c>0.0.0.1</c>), so different clients can get the same text and the client cannot be found from it.
    /// Do not use the result for access decisions.
    /// </param>
    /// <returns>The address. Null when the connection has no address.</returns>
    public static string GetClientIpAddress(this HttpContext httpContext, bool alwaysMapToIPv4)
        => alwaysMapToIPv4 ? httpContext?.Connection.RemoteIpAddress?.MapToIPv4().ToString() : httpContext.GetClientIpAddress();

    [DoesNotReturn]
    internal static void Throw(this HttpResponse response, int statusCode, string messageKey, Exception innerException = null)
    {
        if (!response.HasStarted)
            response.StatusCode = statusCode;

        throw messageKey == null ? new MilvaUserFriendlyException() : new MilvaUserFriendlyException(messageKey, innerException);
    }
}
