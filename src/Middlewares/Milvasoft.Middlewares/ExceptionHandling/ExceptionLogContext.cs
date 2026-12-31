using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Milvasoft.Middlewares.ExceptionHandling;

/// <summary>
/// What <see cref="ExceptionHandlingOptions.LogWriter"/> can log about a failed request.
/// </summary>
public sealed class ExceptionLogContext
{
    private readonly ExceptionHandlingOptions _options;

    internal ExceptionLogContext(HttpContext httpContext, Exception exception, ExceptionMapping mapping, ILogger logger, ExceptionHandlingOptions options)
    {
        HttpContext = httpContext;
        Exception = exception;
        Mapping = mapping;
        Logger = logger;
        _options = options;
    }

    /// <summary>
    /// Context of the request. Its headers, path and query string are not masked, prefer <see cref="Headers"/>, <see cref="Path"/> and
    /// <see cref="QueryString"/>.
    /// </summary>
    public HttpContext HttpContext { get; }

    /// <summary>
    /// The exception that was caught.
    /// </summary>
    public Exception Exception { get; }

    /// <summary>
    /// Status code of the response, and what the resolver returned with it.
    /// </summary>
    public ExceptionMapping Mapping { get; }

    /// <summary>
    /// Logger of the middleware.
    /// </summary>
    public ILogger Logger { get; }

    /// <summary>
    /// Path of the request. Values of sensitive route parameters are masked.
    /// </summary>
    public string Path => RequestLogMasker.Path(HttpContext.Request, _options);

    /// <summary>
    /// Query string of the request. Values of sensitive parameters are masked.
    /// </summary>
    public string QueryString => RequestLogMasker.QueryString(HttpContext.Request, _options);

    /// <summary>
    /// Headers of the request, masked as <see cref="ExceptionHandlingOptions.LoggedHeaders"/> and
    /// <see cref="ExceptionHandlingOptions.LogUnlistedHeaders"/> say.
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers => RequestLogMasker.Headers(HttpContext.Request, _options);
}
