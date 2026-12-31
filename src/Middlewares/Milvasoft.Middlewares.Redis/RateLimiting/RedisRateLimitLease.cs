using System.Threading.RateLimiting;

namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// Result of <see cref="RedisFixedWindowRateLimiter"/>. Permits of a fixed window are not given back when it is disposed.
/// </summary>
internal sealed class RedisRateLimitLease(bool isAcquired, TimeSpan? retryAfter = null, bool isUnavailable = false) : RateLimitLease
{
    private readonly TimeSpan? _retryAfter = retryAfter;

    internal static RedisRateLimitLease Acquired { get; } = new(true);
    internal static RedisRateLimitLease Undecided { get; } = new(false);

    /// <summary>
    /// True when the request is rejected because Redis cannot be reached.
    /// </summary>
    internal bool IsUnavailable { get; } = isUnavailable;

    /// <inheritdoc/>
    public override bool IsAcquired { get; } = isAcquired;

    /// <inheritdoc/>
    public override IEnumerable<string> MetadataNames => _retryAfter == null ? [] : [MetadataName.RetryAfter.Name];

    /// <inheritdoc/>
    public override bool TryGetMetadata(string metadataName, out object metadata)
    {
        metadata = metadataName == MetadataName.RetryAfter.Name ? _retryAfter : null;

        return metadata != null;
    }
}
