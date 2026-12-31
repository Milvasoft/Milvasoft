namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// Keeps the reservations and the responses of idempotent requests.
/// </summary>
/// <remarks>
/// An implementation must reserve atomically: of the concurrent calls with the same key exactly one gets
/// <see cref="IdempotencyReservationState.Acquired"/>. Completing and releasing must only affect the reservation of the given owner. When the
/// store cannot be reached its methods must throw, they must not report a result they do not know.
/// </remarks>
public interface IIdempotencyStore
{
    /// <summary>
    /// Reserves the key, or returns what is stored for it.
    /// </summary>
    /// <param name="key">Key of the request. It is a hash and does not contain the text the client sent.</param>
    /// <param name="fingerprint">Hash of the request, stored with the reservation.</param>
    /// <param name="duration">The reservation is dropped after this time if it is neither completed nor released.</param>
    /// <param name="cancellationToken">Cancels the operation before the key is reserved.</param>
    /// <returns>The state of the key.</returns>
    Task<IdempotencyReservation> ReserveAsync(string key, string fingerprint, TimeSpan duration, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces an acquired reservation with the response.
    /// </summary>
    /// <param name="reservation">Reservation returned by <see cref="ReserveAsync"/>.</param>
    /// <param name="response">Response to store.</param>
    /// <param name="retentionPeriod">How long the response is kept.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>False when the reservation has expired or belongs to another request; nothing is stored then.</returns>
    Task<bool> CompleteAsync(IdempotencyReservation reservation, IdempotentResponse response, TimeSpan retentionPeriod, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drops an acquired reservation, so that the client can try again.
    /// </summary>
    /// <param name="reservation">Reservation returned by <see cref="ReserveAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>False when the reservation has expired or belongs to another request; nothing is dropped then.</returns>
    Task<bool> ReleaseAsync(IdempotencyReservation reservation, CancellationToken cancellationToken = default);
}
