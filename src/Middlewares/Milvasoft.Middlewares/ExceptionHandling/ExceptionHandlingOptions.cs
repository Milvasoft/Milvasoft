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
    /// <see cref="ExceptionResolver"/> for mappings that also depend on the request or on the status code already set on the response.
    /// It is called first. Return null to continue with <see cref="ExceptionResolver"/> and then the default rules.
    /// </summary>
    public Func<HttpContext, Exception, ExceptionMapping> ContextExceptionResolver { get; set; }

    /// <summary>
    /// Writes the response instead of the default JSON serialization of the envelope, for endpoints with another error contract.
    /// The status code of the response is already set.
    /// </summary>
    public Func<HttpContext, Response, Task> ResponseWriter { get; set; }

    /// <summary>
    /// <c>Cache-Control</c> header of the error responses. Default is "no-store".
    /// When null, the header is left as the failed request set it. An error response can then be stored by browsers and proxies and be
    /// returned to later requests, for example when the action had set <c>public, max-age</c> before it failed.
    /// </summary>
    public string ResponseCacheControl { get; set; } = "no-store";

    /// <summary>
    /// Handles the exception of a request the client aborted like every other exception: it is logged as an error and gets a 500 response.
    /// Default is false, it is logged at debug level and ends with 499. When enabled, clients that close the connection create error entries,
    /// so real errors are harder to see and anybody can fill the log.
    /// </summary>
    public bool HandleClientAbortAsError { get; set; }

    /// <summary>
    /// Rethrows the exception when the response has already started, so that the server aborts the connection. Default is true.
    /// When disabled, the request ends normally and the client cannot see that the response it received is incomplete.
    /// </summary>
    public bool RethrowWhenResponseStarted { get; set; } = true;

    /// <summary>
    /// Writes the log entry of an exception instead of the default one. It decides the level, the fields and whether there is an entry at
    /// all. It is called for every handled exception, so leaving out 5xx responses hides the failures of the application.
    /// When it throws, the default entry is written.
    /// </summary>
    public Action<ExceptionLogContext> LogWriter { get; set; }

    /// <summary>
    /// Logs the values of all headers except the ones with a sensitive name (<see cref="SensitiveNameFragments"/>,
    /// <see cref="SensitiveNames"/>). Default is false, only <see cref="LoggedHeaders"/> are logged with their values.
    /// When enabled, a credential in a header whose name is not known as sensitive is written to the log.
    /// </summary>
    public bool LogUnlistedHeaders { get; set; }

    /// <summary>
    /// Request headers that are logged with their values. The values of all other headers are masked, unless
    /// <see cref="LogUnlistedHeaders"/> is enabled.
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
