using Microsoft.Extensions.Options;

namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// <see cref="ISecurityStampStore"/> with a cache in the memory of the process.
/// </summary>
internal sealed class InMemorySecurityStampStore(ISecurityStampSource source, SecurityStampCache cache, IOptions<SecurityStampOptions> options) : ISecurityStampStore
{
    private const int _maxAttempts = 3;

    private readonly ISecurityStampSource _source = source;
    private readonly SecurityStampCache _cache = cache;
    private readonly SecurityStampOptions _options = options.Value;

    /// <inheritdoc/>
    public async Task<string> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        for (var attempt = 1; ; attempt++)
        {
            var cached = _cache.Get(userId);

            if (cached != null)
                return cached;

            var version = _cache.GetVersion(userId);
            var stamp = await _source.GetSecurityStampAsync(userId, cancellationToken);

            if (string.IsNullOrEmpty(stamp))
                return null;

            // When the user was invalidated in the meantime the stamp can be the old one, so it is read again.
            if (_options.CacheDuration == TimeSpan.Zero || _cache.TryAdd(userId, stamp, version, _options.CacheDuration) || attempt == _maxAttempts)
                return stamp;
        }
    }

    /// <inheritdoc/>
    public Task InvalidateAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        _cache.Invalidate(userId);

        return Task.CompletedTask;
    }
}
