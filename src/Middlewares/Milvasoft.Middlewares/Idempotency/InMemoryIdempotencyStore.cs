using Milvasoft.Middlewares.Internal;

namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// <see cref="IIdempotencyStore"/> in the memory of the process. It does not see the requests of other servers and forgets everything on a
/// restart, use it for a single server or for tests.
/// </summary>
/// <param name="timeProvider">Source of the time. When null, the system time is used.</param>
public class InMemoryIdempotencyStore(TimeProvider timeProvider = null) : IIdempotencyStore
{
    private readonly ExpiringDictionary<IdempotencyReservation> _entries = new(timeProvider ?? TimeProvider.System);

    /// <inheritdoc/>
    public Task<IdempotencyReservation> ReserveAsync(string key, string fingerprint, TimeSpan duration, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var reservation = IdempotencyReservation.Acquired(key, fingerprint);
        var existing = _entries.AddOrGetExisting(key, reservation, duration);

        return Task.FromResult(existing switch
        {
            null => reservation,
            { State: IdempotencyReservationState.Completed } => existing,
            _ => IdempotencyReservation.InProgress(key, existing.Fingerprint)
        });
    }

    /// <inheritdoc/>
    public Task<bool> CompleteAsync(IdempotencyReservation reservation, IdempotentResponse response, TimeSpan retentionPeriod, CancellationToken cancellationToken = default)
        => Task.FromResult(_entries.TryReplace(reservation.Key,
                                               existing => IsOwner(existing, reservation),
                                               IdempotencyReservation.Completed(reservation.Key, reservation.Fingerprint, response),
                                               retentionPeriod));

    /// <inheritdoc/>
    public Task<bool> ReleaseAsync(IdempotencyReservation reservation, CancellationToken cancellationToken = default)
        => Task.FromResult(_entries.TryRemove(reservation.Key, existing => IsOwner(existing, reservation)));

    private static bool IsOwner(IdempotencyReservation existing, IdempotencyReservation reservation)
        => existing.OwnerToken != null && existing.OwnerToken == reservation.OwnerToken;
}
