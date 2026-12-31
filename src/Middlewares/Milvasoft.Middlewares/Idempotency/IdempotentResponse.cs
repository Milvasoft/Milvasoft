namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// Stored response of a completed idempotent request.
/// </summary>
public sealed class IdempotentResponse
{
    /// <summary>
    /// HTTP status code.
    /// </summary>
    public int StatusCode { get; init; }

    /// <summary>
    /// Content type, or null when the response had none.
    /// </summary>
    public string ContentType { get; init; }

    /// <summary>
    /// Body. Empty when the response had none, null when it was larger than <see cref="IdempotencyOptions.MaxResponseBodySize"/> and was not stored.
    /// </summary>
    public byte[] Body { get; init; }

    /// <summary>
    /// Values of <see cref="IdempotencyOptions.StoredHeaders"/> the response had.
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();
}
