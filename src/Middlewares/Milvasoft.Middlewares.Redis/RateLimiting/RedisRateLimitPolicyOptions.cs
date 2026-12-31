using Microsoft.AspNetCore.Http;

namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// Options of a rate limiting policy that counts in Redis.
/// </summary>
public class RedisRateLimitPolicyOptions : RedisFixedWindowRateLimiterOptions
{
    /// <summary>
    /// Counts by the address of the connection also when the user is authenticated. Use it for login and similar endpoints, where a caller
    /// could otherwise get a new limit with every account. Default is false.
    /// </summary>
    public bool PartitionByAddressOnly { get; set; }

    /// <summary>
    /// Number of leading bits of an IPv6 address that identify a client. Default is 64, the network a single subscriber usually gets and can
    /// choose addresses from.
    /// </summary>
    public int Ipv6PrefixLength { get; set; } = 64;

    /// <summary>
    /// Returns what is counted together instead of the user or the address. When it returns null, the default is used. Do not return a value
    /// the client can choose, such as a request header: a new value is a new limit.
    /// </summary>
    public Func<HttpContext, string> PartitionKeyResolver { get; set; }

    /// <summary>
    /// Creates the whole Redis key of the counter, without the prefix of the accessor. By default it is <c>rate-limit:</c>, the policy name and
    /// a hash of the caller. When it returns null, the default is used.
    /// </summary>
    /// <remarks>
    /// The key decides who shares a limit, the other options for the caller are not used. Do not put a value in it that the client can choose,
    /// such as a request header: a new value is a new limit. Policies that create the same key share a counter. The key is not hashed, so user
    /// ids and addresses in it can be read in Redis.
    /// </remarks>
    public Func<HttpContext, string> KeyFactory { get; set; }

    /// <summary>
    /// Localizer key of the 429 response. When null, the key of <c>ExceptionHandlingOptions.StatusCodeMessageKeys</c> is used, "TooManyRequests"
    /// by default.
    /// </summary>
    public string RejectedMessageKey { get; set; }

    internal override void Validate()
    {
        base.Validate();

        ArgumentOutOfRangeException.ThrowIfLessThan(Ipv6PrefixLength, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Ipv6PrefixLength, 128);
    }
}
