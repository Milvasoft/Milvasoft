using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Identity.Accessor;
using Milvasoft.Middlewares.Http;
using Milvasoft.MultiTenancy.Context;
using Milvasoft.MultiTenancy.Options;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;

namespace Milvasoft.Middlewares.Redis.RateLimiting;

/// <summary>
/// Policy with one <see cref="RedisFixedWindowRateLimiter"/> per user, or per address without a user.
/// </summary>
internal sealed class RedisRateLimitPolicy(string name, RedisRateLimitPolicyOptions options) : IRateLimiterPolicy<string>
{
    private readonly string _name = name;
    private readonly RedisRateLimitPolicyOptions _options = options;

    /// <inheritdoc/>
    public Func<OnRejectedContext, CancellationToken, ValueTask> OnRejected { get; } = (context, cancellationToken) => RateLimitRejectionWriter.WriteAsync(context, options.RejectedMessageKey, cancellationToken);

    /// <inheritdoc/>
    public RateLimitPartition<string> GetPartition(HttpContext httpContext)
    {
        var services = httpContext.RequestServices;

        return RateLimitPartition.Get(_options.KeyFactory?.Invoke(httpContext) ?? CreateKey(httpContext),
                                      key => new RedisFixedWindowRateLimiter(services.GetRequiredService<IRedisAccessor>(),
                                                                             key,
                                                                             _options,
                                                                             services.GetService<ILogger<RedisFixedWindowRateLimiter>>(),
                                                                             services.GetService<TimeProvider>()));
    }

    private string CreateKey(HttpContext httpContext)
    {
        // The caller is hashed: it can be long, contain any character and is personal data.
        var caller = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(GetCaller(httpContext)));

        return $"rate-limit:{_name}:{Convert.ToHexStringLower(caller)}";
    }

    private string[] GetCaller(HttpContext httpContext)
    {
        var custom = _options.PartitionKeyResolver?.Invoke(httpContext);

        if (custom != null)
            return ["custom", custom];

        if (!_options.PartitionByAddressOnly)
        {
            var currentUser = httpContext.RequestServices.GetRequiredService<ICurrentUser>();

            if (currentUser.IsAuthenticated && !string.IsNullOrWhiteSpace(currentUser.UserId))
                return ["user", GetTenantId(httpContext, currentUser), currentUser.UserId];
        }

        return ["address", GetNetwork(httpContext)];
    }

    private static string GetTenantId(HttpContext httpContext, ICurrentUser currentUser)
        => httpContext.RequestServices.GetService<ITenantContext>()?.TenantIdentifier?.ToString()
           ?? currentUser.FindClaimValue(httpContext.RequestServices.GetService<TenantResolutionOptions>()?.TenantClaimType ?? TenantResolutionOptions.DefaultTenantClaimType);

    /// <summary>
    /// Returns the IPv4 address or the network of the IPv6 address. Null without an address, all such connections share one limit.
    /// </summary>
    private string GetNetwork(HttpContext httpContext)
    {
        if (!IPAddress.TryParse(httpContext.GetClientIpAddress(), out var address) || address.AddressFamily != AddressFamily.InterNetworkV6)
            return address?.ToString();

        var bytes = address.GetAddressBytes();

        for (var i = 0; i < bytes.Length; i++)
        {
            var networkBits = Math.Clamp(_options.Ipv6PrefixLength - (i * 8), 0, 8);

            bytes[i] &= (byte)(0xFF << (8 - networkBits));
        }

        return new IPAddress(bytes).ToString();
    }
}
