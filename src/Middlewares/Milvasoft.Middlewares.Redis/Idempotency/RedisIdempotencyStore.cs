using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Middlewares.Idempotency;
using StackExchange.Redis;
using System.Text.Json;

namespace Milvasoft.Middlewares.Redis.Idempotency;

/// <summary>
/// <see cref="IIdempotencyStore"/> in Redis, shared by all servers. Keys get the prefix of the Redis accessor.
/// </summary>
/// <param name="redisAccessor">Redis accessor.</param>
public class RedisIdempotencyStore(IRedisAccessor redisAccessor) : IIdempotencyStore
{
    private const string _keyPrefix = "idempotency:";
    private const string _pendingPrefix = "P|";

    // KEYS[1]: key, ARGV[1]: pending value with the owner token, ARGV[2]: duration in milliseconds.
    // Returns nothing when the key is reserved, otherwise the stored value.
    private const string _reserveScript = """
        if redis.call('SET', KEYS[1], ARGV[1], 'NX', 'PX', ARGV[2]) then
            return false
        end
        return redis.call('GET', KEYS[1])
        """;

    // KEYS[1]: key, ARGV[1]: pending value of the owner, ARGV[2]: completed value, ARGV[3]: retention in milliseconds.
    private const string _completeScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            redis.call('SET', KEYS[1], ARGV[2], 'PX', ARGV[3])
            return 1
        end
        return 0
        """;

    // KEYS[1]: key, ARGV[1]: pending value of the owner.
    private const string _releaseScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    private readonly IRedisAccessor _redisAccessor = redisAccessor;

    private sealed record StoredResponse(string Fingerprint, int StatusCode, string ContentType, byte[] Body, IReadOnlyDictionary<string, string> Headers);

    /// <inheritdoc/>
    public async Task<IdempotencyReservation> ReserveAsync(string key, string fingerprint, TimeSpan duration, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var database = GetDatabase();
        var reservation = IdempotencyReservation.Acquired(key, fingerprint);
        RedisResult result;

        try
        {
            result = await database.ScriptEvaluateAsync(_reserveScript, [GetKey(key)], [GetPendingValue(reservation), GetMilliseconds(duration)]);
        }
        catch
        {
            await ReleaseUnansweredAsync(database, reservation);

            throw;
        }

        return result.IsNull ? reservation : Parse(key, (string)result);
    }

    /// <inheritdoc/>
    public async Task<bool> CompleteAsync(IdempotencyReservation reservation, IdempotentResponse response, TimeSpan retentionPeriod, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var stored = new StoredResponse(reservation.Fingerprint, response.StatusCode, response.ContentType, response.Body, response.Headers);

        return (bool)await GetDatabase().ScriptEvaluateAsync(_completeScript,
                                                             [GetKey(reservation.Key)],
                                                             [GetPendingValue(reservation), JsonSerializer.Serialize(stored), GetMilliseconds(retentionPeriod)]);
    }

    /// <inheritdoc/>
    public async Task<bool> ReleaseAsync(IdempotencyReservation reservation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return (bool)await GetDatabase().ScriptEvaluateAsync(_releaseScript, [GetKey(reservation.Key)], [GetPendingValue(reservation)]);
    }

    // While Redis is disconnected a command would wait until its timeout and hold the request.
    private IDatabase GetDatabase()
        => _redisAccessor.IsConnected() ? _redisAccessor.GetDatabase() : throw new InvalidOperationException("Redis is not connected.");

    // The script may have run although its answer did not arrive. Without this the key would stay reserved for a request that was rejected.
    private static async Task ReleaseUnansweredAsync(IDatabase database, IdempotencyReservation reservation)
    {
        try
        {
            await database.ScriptEvaluateAsync(_releaseScript, [GetKey(reservation.Key)], [GetPendingValue(reservation)], CommandFlags.FireAndForget);
        }
        catch (Exception)
        {
            // The caller throws the first error. The reservation is dropped when it expires.
        }
    }

    private static IdempotencyReservation Parse(string key, string value)
    {
        if (value.StartsWith(_pendingPrefix, StringComparison.Ordinal))
            return IdempotencyReservation.InProgress(key, value[(value.LastIndexOf('|') + 1)..]);

        var stored = JsonSerializer.Deserialize<StoredResponse>(value) ?? throw new JsonException("The stored idempotent response is empty.");

        return IdempotencyReservation.Completed(key, stored.Fingerprint, new IdempotentResponse
        {
            StatusCode = stored.StatusCode,
            ContentType = stored.ContentType,
            Body = stored.Body,
            Headers = stored.Headers ?? new Dictionary<string, string>()
        });
    }

    private static RedisKey GetKey(string key) => _keyPrefix + key;

    private static RedisValue GetPendingValue(IdempotencyReservation reservation) => $"{_pendingPrefix}{reservation.OwnerToken}|{reservation.Fingerprint}";

    private static RedisValue GetMilliseconds(TimeSpan duration) => Math.Max(1, (long)duration.TotalMilliseconds);
}
