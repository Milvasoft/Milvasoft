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

    internal override void Validate()
    {
        base.Validate();

        ArgumentOutOfRangeException.ThrowIfLessThan(Ipv6PrefixLength, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Ipv6PrefixLength, 128);
    }
}
