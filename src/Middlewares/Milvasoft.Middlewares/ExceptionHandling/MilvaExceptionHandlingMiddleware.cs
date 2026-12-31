using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Core.Utils.Constants;
using System.Diagnostics;
using System.Globalization;

namespace Milvasoft.Middlewares.ExceptionHandling;

/// <summary>
/// Catches the exceptions of the following middlewares and returns them in the Milvasoft response envelope.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="MilvaUserFriendlyException"/> is returned with its localized message. Its status code is the error status code already set on
/// the response, otherwise it is derived from <see cref="MilvaBaseException.ExceptionCode"/>, otherwise it is 400.
/// </para>
/// <para>
/// A <see cref="BadHttpRequestException"/> keeps its status code. Every other exception is returned as 500 with a general message.
/// Exception messages and stack traces are only written when <see cref="ExceptionHandlingOptions.IncludeExceptionDetails"/> is enabled.
/// </para>
/// <para>
/// Exceptions of requests the client aborted are not logged as errors. When the response has already started, the exception is rethrown
/// so that the server aborts the connection.
/// </para>
/// </remarks>
/// <param name="next">Next middleware.</param>
/// <param name="options">Options of the middleware.</param>
/// <param name="logger">Logger of the middleware.</param>
public class MilvaExceptionHandlingMiddleware(RequestDelegate next,
                                              IOptions<ExceptionHandlingOptions> options,
                                              ILogger<MilvaExceptionHandlingMiddleware> logger)
{
    private const string _detailsMessageKey = "ExceptionDetails";

    // Message of a MilvaUserFriendlyException that was created without one.
    private static readonly string _emptyExceptionMessage = $"{MilvaException.Base}Exception";

    // Headers that describe the body the failed request would have had.
    private static readonly string[] _contentHeaders =
    [
        HeaderNames.ContentLength,
        HeaderNames.ContentType,
        HeaderNames.ContentEncoding,
        HeaderNames.ContentDisposition,
        HeaderNames.ContentRange,
        HeaderNames.ETag,
        HeaderNames.LastModified,
        HeaderNames.Expires
    ];

    private readonly RequestDelegate _next = next;
    private readonly ExceptionHandlingOptions _options = options.Value;
    private readonly ILogger<MilvaExceptionHandlingMiddleware> _logger = logger;

    /// <summary>
    /// Calls the next middleware and handles its exception.
    /// </summary>
    /// <param name="context">Context of the request.</param>
    /// <returns></returns>
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (!_options.HandleClientAbortAsError
                                   && ex is OperationCanceledException or IOException
                                   && context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug("The request was aborted by the client. TraceId: {TraceId}", GetTraceId(context));

            if (!context.Response.HasStarted)
                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
        }
        catch (Exception ex)
        {
            var mapping = Resolve(context, ex);

            WriteLog(context, ex, mapping);

            if (context.Response.HasStarted)
            {
                _logger.LogWarning("The response has already started, the error response cannot be written. TraceId: {TraceId}", GetTraceId(context));

                if (_options.RethrowWhenResponseStarted)
                    throw;

                return;
            }

            var feature = new ExceptionHandlerFeature { Error = ex, Path = context.Request.Path };

            context.Features.Set<IExceptionHandlerFeature>(feature);
            context.Features.Set<IExceptionHandlerPathFeature>(feature);

            await WriteResponseAsync(context, ex, mapping);
        }
    }

    private ExceptionMapping Resolve(HttpContext context, Exception exception)
    {
        var mapping = _options.ContextExceptionResolver?.Invoke(context, exception) ?? _options.ExceptionResolver?.Invoke(exception);

        if (mapping != null)
            return mapping;

        return exception switch
        {
            MilvaUserFriendlyException userFriendly => new ExceptionMapping(GetStatusCode(context, userFriendly)),
            BadHttpRequestException badRequest => new ExceptionMapping(badRequest.StatusCode),
            _ => new ExceptionMapping(StatusCodes.Status500InternalServerError)
        };
    }

    private static int GetStatusCode(HttpContext context, MilvaUserFriendlyException exception)
    {
        if (context.Response.StatusCode >= StatusCodes.Status400BadRequest)
            return context.Response.StatusCode;

        return (MilvaException)exception.ExceptionCode switch
        {
            MilvaException.NotLoggedInUser => StatusCodes.Status401Unauthorized,
            MilvaException.CannotFindEntity => StatusCodes.Status404NotFound,
            MilvaException.AddingNewEntityWithExistsId
                or MilvaException.DeletingEntityWithRelations
                or MilvaException.AnotherLoginExists
                or MilvaException.CannotUpdateOrDeleteDefaultRecord => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
    }

    private void WriteLog(HttpContext context, Exception exception, ExceptionMapping mapping)
    {
        if (_options.LogWriter == null)
        {
            Log(context, exception, mapping.StatusCode);

            return;
        }

        try
        {
            _options.LogWriter(new ExceptionLogContext(context, exception, mapping, _logger, _options));
        }
        catch (Exception ex)
        {
            // A failing log writer must hide neither the exception nor the error response.
            _logger.LogWarning(ex, "The configured log writer failed. TraceId: {TraceId}", GetTraceId(context));

            Log(context, exception, mapping.StatusCode);
        }
    }

    private void Log(HttpContext context, Exception exception, int statusCode)
    {
        var level = statusCode >= StatusCodes.Status500InternalServerError ? LogLevel.Error
                    : exception is MilvaUserFriendlyException ? LogLevel.Debug
                    : LogLevel.Warning;

        if (!_logger.IsEnabled(level))
            return;

        _logger.Log(level,
                    exception,
                    "Request failed with status code {StatusCode}. TraceId: {TraceId} {Method} {Path}{QueryString} Headers: {Headers}",
                    statusCode,
                    GetTraceId(context),
                    context.Request.Method,
                    RequestLogMasker.Path(context.Request, _options),
                    RequestLogMasker.QueryString(context.Request, _options),
                    RequestLogMasker.Headers(context.Request, _options));
    }

    private Task WriteResponseAsync(HttpContext context, Exception exception, ExceptionMapping mapping)
    {
        var httpResponse = context.Response;

        foreach (var header in _contentHeaders)
            httpResponse.Headers.Remove(header);

        if (_options.ResponseCacheControl != null)
            httpResponse.Headers.CacheControl = _options.ResponseCacheControl;

        // Drops what was written to a buffered body before the exception.
        if (httpResponse.Body.CanSeek)
            httpResponse.Body.SetLength(0);

        httpResponse.StatusCode = mapping.StatusCode;

        var response = Response.Error(CreateMessage(context, exception, mapping));

        response.StatusCode = mapping.StatusCode;

        if (_options.IncludeExceptionDetails)
            response.AddMessage(_detailsMessageKey, exception.ToString(), MessageType.Error);

        return _options.ResponseWriter?.Invoke(context, response) ?? httpResponse.WriteAsJsonAsync(response);
    }

    private ResponseMessage CreateMessage(HttpContext context, Exception exception, ExceptionMapping mapping)
    {
        var userFriendly = exception as MilvaUserFriendlyException;
        var type = mapping.MessageType
                   ?? (userFriendly != null || mapping.StatusCode < StatusCodes.Status500InternalServerError ? MessageType.Warning : MessageType.Error);
        var key = mapping.MessageKey;
        var arguments = key == null ? null : mapping.MessageArguments;

        if (key == null && userFriendly != null && userFriendly.Message != _emptyExceptionMessage)
        {
            if (!userFriendly.UseLocalizerKey)
                return new ResponseMessage(string.Empty, userFriendly.Message, type);

            key = userFriendly.Message;
            arguments = userFriendly.ExceptionObject;
        }

        if (key == null)
        {
            var isUnhandled = userFriendly == null && mapping.StatusCode >= StatusCodes.Status500InternalServerError;

            key = isUnhandled ? _options.UnhandledExceptionMessageKey
                              : _options.StatusCodeMessageKeys.TryGetValue(mapping.StatusCode, out var statusKey) ? statusKey : LocalizerKeys.Failed;
        }

        var fallback = key == _options.UnhandledExceptionMessageKey ? _options.UnhandledExceptionFallbackMessage : Format(key, arguments);

        return new ResponseMessage(key, Localize(context, key, arguments) ?? fallback, type);
    }

    /// <summary>
    /// Returns the resource of <paramref name="key"/>, or null when there is none. Never throws, because it runs while an error is handled.
    /// </summary>
    private string Localize(HttpContext context, string key, object[] arguments)
    {
        try
        {
            // The culture set by the request localization middleware does not flow back to the middlewares before it.
            var requestCulture = context.Features.Get<IRequestCultureFeature>()?.RequestCulture;

            if (requestCulture != null)
            {
                CultureInfo.CurrentCulture = requestCulture.Culture;
                CultureInfo.CurrentUICulture = requestCulture.UICulture;
            }

            var localizer = context.RequestServices?.GetService<IMilvaLocalizer>();

            if (localizer == null)
                return null;

            var localized = arguments is { Length: > 0 } ? localizer[key, arguments] : localizer[key];

            return localized?.ResourceFound == true ? localized.Value : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The error message with the key {MessageKey} could not be localized.", key);

            return null;
        }
    }

    private static string Format(string message, object[] arguments)
    {
        if (arguments is not { Length: > 0 })
            return message;

        try
        {
            return string.Format(CultureInfo.CurrentCulture, message, arguments);
        }
        catch (FormatException)
        {
            return message;
        }
    }

    private static string GetTraceId(HttpContext context) => Activity.Current?.Id ?? context.TraceIdentifier;
}
