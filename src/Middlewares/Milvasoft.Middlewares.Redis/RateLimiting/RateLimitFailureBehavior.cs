namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// What a Redis rate limiter does while Redis cannot be reached.
/// </summary>
public enum RateLimitFailureBehavior : byte
{
    /// <summary>
    /// Counts in the memory of each server with the same limit. With n servers a client gets at most n times the limit.
    /// </summary>
    UseLocalLimit,

    /// <summary>
    /// Allows every request.
    /// </summary>
    Allow,

    /// <summary>
    /// Rejects every request.
    /// </summary>
    Reject
}
