using Milvasoft.Components.Rest.Enums;

namespace Milvasoft.Middlewares.ExceptionHandling;

/// <summary>
/// HTTP status code and message of an exception, returned by <see cref="ExceptionHandlingOptions.ExceptionResolver"/>.
/// </summary>
/// <param name="StatusCode">HTTP status code of the response.</param>
/// <param name="MessageKey">
/// Resource key, or the text itself, of the response message. When null, the message of a user friendly exception is used and,
/// for every other exception, the default message of <paramref name="StatusCode"/>.
/// </param>
public sealed record ExceptionMapping(int StatusCode, string MessageKey = null)
{
    /// <summary>
    /// Values the message of <see cref="MessageKey"/> is formatted with. Not used when <see cref="MessageKey"/> is null.
    /// </summary>
    public object[] MessageArguments { get; init; }

    /// <summary>
    /// Type of the response message. When null, it is a warning for user friendly exceptions and status codes below 500, otherwise an error.
    /// </summary>
    public MessageType? MessageType { get; init; }
}
