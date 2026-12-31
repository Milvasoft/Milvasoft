namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// State of an idempotency key.
/// </summary>
public enum IdempotencyReservationState
{
    /// <summary>
    /// The caller owns the key and must complete or release it.
    /// </summary>
    Acquired,

    /// <summary>
    /// Another request owns the key and is still running.
    /// </summary>
    InProgress,

    /// <summary>
    /// A request has completed with the key.
    /// </summary>
    Completed
}

/// <summary>
/// Result of <see cref="IIdempotencyStore.ReserveAsync"/>.
/// </summary>
public sealed class IdempotencyReservation
{
    private IdempotencyReservation(IdempotencyReservationState state, string key, string fingerprint)
    {
        State = state;
        Key = key;
        Fingerprint = fingerprint;
    }

    /// <summary>
    /// State of the key.
    /// </summary>
    public IdempotencyReservationState State { get; }

    /// <summary>
    /// The key.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Fingerprint of the request that reserved the key.
    /// </summary>
    public string Fingerprint { get; }

    /// <summary>
    /// Random token of the owner. Only set when <see cref="State"/> is <see cref="IdempotencyReservationState.Acquired"/>.
    /// </summary>
    public string OwnerToken { get; private init; }

    /// <summary>
    /// Stored response. Only set when <see cref="State"/> is <see cref="IdempotencyReservationState.Completed"/>.
    /// </summary>
    public IdempotentResponse Response { get; private init; }

    /// <summary>
    /// Creates the result of a reserved key with a new owner token.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="fingerprint">Fingerprint of the request.</param>
    /// <returns>The reservation.</returns>
    public static IdempotencyReservation Acquired(string key, string fingerprint)
        => new(IdempotencyReservationState.Acquired, key, fingerprint) { OwnerToken = Guid.NewGuid().ToString("N") };

    /// <summary>
    /// Creates the result of a key another request owns.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="fingerprint">Stored fingerprint.</param>
    /// <returns>The reservation.</returns>
    public static IdempotencyReservation InProgress(string key, string fingerprint) => new(IdempotencyReservationState.InProgress, key, fingerprint);

    /// <summary>
    /// Creates the result of a completed key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="fingerprint">Stored fingerprint.</param>
    /// <param name="response">Stored response.</param>
    /// <returns>The reservation.</returns>
    public static IdempotencyReservation Completed(string key, string fingerprint, IdempotentResponse response)
        => new(IdempotencyReservationState.Completed, key, fingerprint) { Response = response };
}
