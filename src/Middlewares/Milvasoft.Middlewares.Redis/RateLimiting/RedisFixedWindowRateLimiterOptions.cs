namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// Options of <see cref="RedisFixedWindowRateLimiter"/>.
/// </summary>
public class RedisFixedWindowRateLimiterOptions
{
    /// <summary>
    /// Number of permits in a window. Required, must be positive.
    /// </summary>
    public int PermitLimit { get; set; }

    /// <summary>
    /// Length of a window. It begins with the first permit, see <see cref="AlignWindowToClock"/>. Required, at least one millisecond.
    /// </summary>
    public TimeSpan Window { get; set; }

    /// <summary>
    /// Begins the windows at multiples of <see cref="Window"/> since 1970-01-01 UTC instead of at the first permit, so a window of one minute
    /// ends with the minute for all callers. Default is false. When enabled, a caller can know when the window ends and use the limit twice
    /// around that time, and all rejected callers may come back at the same moment. The local limit used without Redis is not aligned.
    /// </summary>
    public bool AlignWindowToClock { get; set; }

    /// <summary>
    /// Behavior while Redis cannot be reached. Default is <see cref="RateLimitFailureBehavior.UseLocalLimit"/>: a failure of Redis neither
    /// stops the application nor removes the protection.
    /// </summary>
    public RateLimitFailureBehavior FailureBehavior { get; set; } = RateLimitFailureBehavior.UseLocalLimit;

    internal virtual void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(PermitLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(Window, TimeSpan.FromMilliseconds(1));

        if (!Enum.IsDefined(FailureBehavior))
            throw new ArgumentOutOfRangeException(nameof(FailureBehavior), FailureBehavior, null);
    }
}
