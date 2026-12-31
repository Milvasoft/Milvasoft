using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Middlewares.SecurityStamp;
using StackExchange.Redis;

namespace Milvasoft.Middlewares.Redis.SecurityStamp;

/// <summary>
/// <see cref="ISecurityStampStore"/> with a cache in Redis that all servers share, so an invalidation is effective on all of them at once.
/// </summary>
/// <remarks>
/// <para>
/// A reader that finds no stamp leaves a lease with a random token under the key and reads the source. It can only cache the stamp while its
/// lease is still there. An invalidation deletes the key and with it the lease, so a stamp that was read before is not cached.
/// </para>
/// <para>
/// When Redis cannot be reached the stamp is read from the source. <see cref="InvalidateAsync"/> throws then, because the old stamp can
/// still be in the cache for <see cref="SecurityStampOptions.CacheDuration"/>.
/// </para>
/// </remarks>
/// <param name="redisAccessor">Redis accessor.</param>
/// <param name="source">Source of the stamps.</param>
/// <param name="options">Options of the validation.</param>
/// <param name="logger">Logger of the store.</param>
public class RedisSecurityStampStore(IRedisAccessor redisAccessor,
                                     ISecurityStampSource source,
                                     IOptions<SecurityStampOptions> options,
                                     ILogger<RedisSecurityStampStore> logger) : ISecurityStampStore
{
    private const int _maxAttempts = 3;
    private const string _keyPrefix = "security-stamp:";
    private const string _stampPrefix = "S|";
    private const string _leasePrefix = "L|";

    // A reader that needs longer does not cache its stamp. While a lease exists the other readers read the source.
    private static readonly TimeSpan _leaseDuration = TimeSpan.FromSeconds(10);

    // KEYS[1]: key, ARGV[1]: lease, ARGV[2]: duration of the lease in milliseconds.
    // Returns the cached stamp, the given lease when it was set, or nothing when another reader has a lease.
    private const string _readScript = """
        local value = redis.call('GET', KEYS[1])
        if not value then
            redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
            return ARGV[1]
        end
        if string.sub(value, 1, 2) == 'S|' then
            return value
        end
        return false
        """;

    // KEYS[1]: key, ARGV[1]: lease of the reader, ARGV[2]: stamp, ARGV[3]: cache duration in milliseconds.
    private const string _cacheScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            redis.call('SET', KEYS[1], ARGV[2], 'PX', ARGV[3])
            return 1
        end
        return 0
        """;

    private readonly IRedisAccessor _redisAccessor = redisAccessor;
    private readonly ISecurityStampSource _source = source;
    private readonly SecurityStampOptions _options = options.Value;
    private readonly ILogger<RedisSecurityStampStore> _logger = logger;

    /// <inheritdoc/>
    public async Task<string> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        for (var attempt = 1; ; attempt++)
        {
            var lease = $"{_leasePrefix}{Guid.NewGuid():N}";
            var cached = await ReadCacheAsync(userId, lease);

            if (cached != null && cached.StartsWith(_stampPrefix, StringComparison.Ordinal))
                return cached[_stampPrefix.Length..];

            var stamp = await _source.GetSecurityStampAsync(userId, cancellationToken);

            if (string.IsNullOrEmpty(stamp))
                return null;

            // Without the lease the user was invalidated in the meantime and the stamp can be the old one, so it is read again.
            if (cached != lease || await TryCacheAsync(userId, lease, stamp) || attempt == _maxAttempts)
                return stamp;
        }
    }

    /// <inheritdoc/>
    public Task InvalidateAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        if (!_redisAccessor.IsConnected())
            throw new InvalidOperationException("Redis is not connected, the cached security stamp could not be removed.");

        return _redisAccessor.GetDatabase().KeyDeleteAsync(GetKey(userId));
    }

    /// <summary>
    /// Returns the result of the script, or null when there is no cache.
    /// </summary>
    private async Task<string> ReadCacheAsync(string userId, string lease)
    {
        // While Redis is disconnected a command would wait until its timeout and hold the request.
        if (_options.CacheDuration == TimeSpan.Zero || !_redisAccessor.IsConnected())
            return null;

        try
        {
            return (string)await _redisAccessor.GetDatabase().ScriptEvaluateAsync(_readScript, [GetKey(userId)], [lease, (long)_leaseDuration.TotalMilliseconds]);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The security stamp cache could not be read, the source is used.");

            return null;
        }
    }

    /// <summary>
    /// Returns false when the lease is gone.
    /// </summary>
    private async Task<bool> TryCacheAsync(string userId, string lease, string stamp)
    {
        try
        {
            return (bool)await _redisAccessor.GetDatabase().ScriptEvaluateAsync(_cacheScript,
                                                                                [GetKey(userId)],
                                                                                [lease, _stampPrefix + stamp, Math.Max(1, (long)_options.CacheDuration.TotalMilliseconds)]);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The security stamp could not be cached.");

            return true;
        }
    }

    private static RedisKey GetKey(string userId) => _keyPrefix + userId;
}
