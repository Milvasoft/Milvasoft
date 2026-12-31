namespace Milvasoft.Middlewares.ExceptionHandling;

/// <summary>
/// HTTP status code and message of an exception, returned by <see cref="ExceptionHandlingOptions.ExceptionResolver"/>.
/// </summary>
/// <param name="StatusCode">HTTP status code of the response.</param>
/// <param name="MessageKey">
/// Resource key, or the text itself, of the response message. When null, the message of a user friendly exception is used and,
/// for every other exception, the default message of <paramref name="StatusCode"/>.
/// </param>
public sealed record ExceptionMapping(int StatusCode, string MessageKey = null);
