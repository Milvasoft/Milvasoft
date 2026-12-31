namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// Default localizer keys of the errors of <see cref="MilvaIdempotentAttribute"/>. <see cref="IdempotencyOptions"/> can replace
/// <see cref="KeyReused"/> and <see cref="InProgress"/>.
/// </summary>
public static class IdempotencyMessageKeys
{
    /// <summary>
    /// 400, the key is missing although it is required, too long or contains characters that are not allowed.
    /// </summary>
    public const string InvalidKey = "InvalidIdempotencyKey";

    /// <summary>
    /// 422, the key was used before with another request.
    /// </summary>
    public const string KeyReused = "IdempotencyKeyReused";

    /// <summary>
    /// 409, the first request with the key is still running.
    /// </summary>
    public const string InProgress = "IdempotentRequestInProgress";

    /// <summary>
    /// 409, the first request has completed but its response was too large to be stored.
    /// </summary>
    public const string ResponseNotStored = "IdempotentResponseNotStored";

    /// <summary>
    /// 503, the store cannot be reached.
    /// </summary>
    public const string StoreUnavailable = "IdempotencyStoreUnavailable";
}
