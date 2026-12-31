using Microsoft.Extensions.Logging;
using Milvasoft.Caching.Redis.Accessor;
using StackExchange.Redis;
using System.Threading.RateLimiting;

namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// Fixed window rate limiter that counts in Redis, so all servers share one limit.
/// </summary>
/// <remarks>
/// <para>
/// Counting and expiration are one script that uses the clock of Redis. Differences between the clocks of the servers have no effect.
/// </para>
/// <para>
/// Only <see cref="RateLimiter.AcquireAsync(int, CancellationToken)"/> asks Redis. <see cref="RateLimiter.AttemptAcquire(int)"/> cannot do
/// that without blocking the thread and always returns a lease that is not acquired. The rate limiting middleware calls the asynchronous
/// method then. Nothing is queued and rejected requests are not counted.
/// </para>
/// </remarks>
public sealed class RedisFixedWindowRateLimiter : RateLimiter
{
    private static readonly TimeSpan _unavailableRetryAfter = TimeSpan.FromSeconds(1);

    // KEYS[1]: key, ARGV[1]: permit limit, ARGV[2]: window in milliseconds, ARGV[3]: requested permits, ARGV[4]: only sent when the windows
    // are aligned to the clock.
    // Returns 1 when the permits are acquired and the milliseconds until the window ends.
    // A window that ends later than a whole window from now comes from a longer window that was configured before.
    private const string _acquireScript = """
        local time = redis.call('TIME')
        local now = tonumber(time[1]) * 1000 + math.floor(tonumber(time[2]) / 1000)
        local limit = tonumber(ARGV[1])
        local window = tonumber(ARGV[2])
        local permits = tonumber(ARGV[3])
        local values = redis.call('HMGET', KEYS[1], 'count', 'end')
        local count = tonumber(values[1])
        local windowEnd = tonumber(values[2])
        if not count or not windowEnd or windowEnd <= now or windowEnd - now > window then
            count = 0
            windowEnd = now + window
            if ARGV[4] then
                windowEnd = (math.floor(now / window) + 1) * window
            end
        end
        if count + math.max(permits, 1) > limit then
            return {0, windowEnd - now}
        end
        if permits > 0 then
            local expiration = string.format('%.0f', windowEnd)
            redis.call('HSET', KEYS[1], 'count', count + permits, 'end', expiration)
            redis.call('PEXPIREAT', KEYS[1], expiration)
        end
        return {1, windowEnd - now}
        """;

    private readonly IRedisAccessor _redisAccessor;
    private readonly RedisKey _key;
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly bool _alignWindowToClock;
    private readonly RateLimitFailureBehavior _failureBehavior;
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _localLock = new();

    private long _localWindowStart;
    private int _localCount;
    private long _lastUsed;
    private int _activeCount;
    private bool _isFailing;

    /// <summary>
    /// Creates a limiter for one key.
    /// </summary>
    /// <param name="redisAccessor">Redis accessor. The limiter keeps it.</param>
    /// <param name="key">Key of the counter, without the prefix of the accessor. Limiters with the same key share their permits.</param>
    /// <param name="options">Options, read once.</param>
    /// <param name="logger">Gets a warning when Redis cannot be reached. Optional.</param>
    /// <param name="timeProvider">Clock of the local limit and of <see cref="IdleDuration"/>. Null for the system clock.</param>
    public RedisFixedWindowRateLimiter(IRedisAccessor redisAccessor, string key, RedisFixedWindowRateLimiterOptions options, ILogger logger = null, TimeProvider timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(redisAccessor);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(options);

        options.Validate();

        _redisAccessor = redisAccessor;
        _key = key;
        _permitLimit = options.PermitLimit;
        _window = options.Window;
        _alignWindowToClock = options.AlignWindowToClock;
        _failureBehavior = options.FailureBehavior;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _lastUsed = _timeProvider.GetTimestamp();
    }

    /// <summary>
    /// Time since the last use. Null while the limiter is in use or counts in memory, it must not be disposed then.
    /// </summary>
    public override TimeSpan? IdleDuration
    {
        get
        {
            if (Volatile.Read(ref _activeCount) > 0)
                return null;

            lock (_localLock)
                if (_localCount > 0 && _timeProvider.GetElapsedTime(_localWindowStart) < _window)
                    return null;

            return _timeProvider.GetElapsedTime(Volatile.Read(ref _lastUsed));
        }
    }

    /// <summary>
    /// Returns null, the state is in Redis.
    /// </summary>
    /// <returns>Null.</returns>
    public override RateLimiterStatistics GetStatistics() => null;

    /// <inheritdoc/>
    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        ThrowIfOverLimit(permitCount);

        Volatile.Write(ref _lastUsed, _timeProvider.GetTimestamp());

        return RedisRateLimitLease.Undecided;
    }

    /// <inheritdoc/>
    protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
    {
        ThrowIfOverLimit(permitCount);

        Interlocked.Increment(ref _activeCount);

        try
        {
            return await AcquireFromRedisAsync(permitCount, cancellationToken) ?? AcquireWithoutRedis(permitCount);
        }
        finally
        {
            Volatile.Write(ref _lastUsed, _timeProvider.GetTimestamp());
            Interlocked.Decrement(ref _activeCount);
        }
    }

    /// <summary>
    /// Returns null when Redis cannot be reached.
    /// </summary>
    private async Task<RedisRateLimitLease> AcquireFromRedisAsync(int permitCount, CancellationToken cancellationToken)
    {
        // While Redis is disconnected a command would wait until its timeout and hold the request.
        if (!_redisAccessor.IsConnected())
        {
            LogFailure(null);

            return null;
        }

        RedisValue[] values = [_permitLimit, (long)_window.TotalMilliseconds, permitCount];

        if (_alignWindowToClock)
            values = [.. values, 1];

        try
        {
            var result = (long[])await _redisAccessor.GetDatabase()
                                                     .ScriptEvaluateAsync(_acquireScript, [_key], values)
                                                     .WaitAsync(cancellationToken);

            Volatile.Write(ref _isFailing, false);

            return result[0] == 1 ? RedisRateLimitLease.Acquired : new RedisRateLimitLease(false, TimeSpan.FromMilliseconds(result[1]));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailure(ex);

            return null;
        }
    }

    private RedisRateLimitLease AcquireWithoutRedis(int permitCount) => _failureBehavior switch
    {
        RateLimitFailureBehavior.Allow => RedisRateLimitLease.Acquired,
        RateLimitFailureBehavior.Reject => new RedisRateLimitLease(false, _unavailableRetryAfter, isUnavailable: true),
        _ => AcquireLocally(permitCount)
    };

    private RedisRateLimitLease AcquireLocally(int permitCount)
    {
        lock (_localLock)
        {
            if (_localCount == 0 || _timeProvider.GetElapsedTime(_localWindowStart) >= _window)
            {
                _localCount = 0;
                _localWindowStart = _timeProvider.GetTimestamp();
            }

            if (Math.Max(permitCount, 1) > _permitLimit - _localCount)
                return new RedisRateLimitLease(false, _window - _timeProvider.GetElapsedTime(_localWindowStart));

            _localCount += permitCount;

            return RedisRateLimitLease.Acquired;
        }
    }

    // Once per limiter and outage. A warning for every request would flood the log.
    private void LogFailure(Exception exception)
    {
        if (Interlocked.Exchange(ref _isFailing, true))
            return;

        _logger?.LogWarning(exception, "Redis cannot be reached, the rate limiter uses its failure behavior {FailureBehavior}.", _failureBehavior);
    }

    private void ThrowIfOverLimit(int permitCount) => ArgumentOutOfRangeException.ThrowIfGreaterThan(permitCount, _permitLimit);
}
