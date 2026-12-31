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
    /// Length of a window. It begins with the first permit. Required, at least one millisecond.
    /// </summary>
    public TimeSpan Window { get; set; }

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
