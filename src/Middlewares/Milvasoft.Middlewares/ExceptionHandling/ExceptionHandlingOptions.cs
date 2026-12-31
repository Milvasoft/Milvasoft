using Microsoft.AspNetCore.Http;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Utils.Constants;

namespace Milvasoft.Middlewares.ExceptionHandling;

/// <summary>
/// Options of <see cref="MilvaExceptionHandlingMiddleware"/>.
/// </summary>
public class ExceptionHandlingOptions
{
    /// <summary>
    /// Adds the exception, its stack trace and its inner exceptions to the response as a message with the key "ExceptionDetails".
    /// Default is false in every environment. Do not enable it where clients must not see the internals of the application.
    /// </summary>
    public bool IncludeExceptionDetails { get; set; }

    /// <summary>
    /// Resource key of the message of unhandled exceptions. Default is "UnhandledException".
    /// </summary>
    public string UnhandledExceptionMessageKey { get; set; } = "UnhandledException";

    /// <summary>
    /// Message of unhandled exceptions when there is no resource for <see cref="UnhandledExceptionMessageKey"/>.
    /// </summary>
    public string UnhandledExceptionFallbackMessage { get; set; } = LocalizerKeys.DefaultErrorMessage;

    /// <summary>
    /// Resource keys used by status code when an exception carries no message of its own.
    /// Defaults: 401 "Unauthorized", 403 "Forbidden", 419 "SessionTimeout", 429 "TooManyRequests".
    /// Other status codes use <see cref="LocalizerKeys.Failed"/>.
    /// </summary>
    public IDictionary<int, string> StatusCodeMessageKeys { get; } = new Dictionary<int, string>
    {
        [StatusCodes.Status401Unauthorized] = "Unauthorized",
        [StatusCodes.Status403Forbidden] = "Forbidden",
        [StatusCodes.Status419AuthenticationTimeout] = "SessionTimeout",
        [StatusCodes.Status429TooManyRequests] = "TooManyRequests"
    };

    /// <summary>
    /// Maps an exception to a status code and a message, for example a unique constraint violation of the database to 409.
    /// It is called before the default rules. Return null to keep them.
    /// </summary>
    public Func<Exception, ExceptionMapping> ExceptionResolver { get; set; }

    /// <summary>
    /// Writes the response instead of the default JSON serialization of the envelope, for endpoints with another error contract.
    /// The status code of the response is already set.
    /// </summary>
    public Func<HttpContext, Response, Task> ResponseWriter { get; set; }

    /// <summary>
    /// Request headers that are logged with their values. The values of all other headers are masked.
    /// </summary>
    public ISet<string> LoggedHeaders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Accept",
        "Accept-Encoding",
        "Accept-Language",
        "Content-Length",
        "Content-Type",
        "Host",
        "User-Agent"
    };

    /// <summary>
    /// A query, route or header value is masked in the logs when its name contains one of these texts.
    /// Names are compared without case and without characters other than letters and digits, so "api_key" matches "apikey".
    /// </summary>
    public ISet<string> SensitiveNameFragments { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "passwd",
        "pwd",
        "passphrase",
        "secret",
        "token",
        "otp",
        "apikey",
        "authorization",
        "credential",
        "signature",
        "cookie",
        "session"
    };

    /// <summary>
    /// A query, route or header value is masked in the logs when its whole name is one of these. For names that are too short to be
    /// searched as a part of another name. Compared like <see cref="SensitiveNameFragments"/>.
    /// </summary>
    public ISet<string> SensitiveNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "auth",
        "code",
        "cvc",
        "cvv",
        "jwt",
        "key",
        "pin",
        "sig"
    };
}
