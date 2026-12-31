using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Identity.Builder;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.Middlewares.Redis.Idempotency;
using Milvasoft.Middlewares.Redis.RateLimiting;
using Milvasoft.Middlewares.Redis.SecurityStamp;
using Milvasoft.Middlewares.SecurityStamp;

namespace Milvasoft.Middlewares.Redis;

/// <summary>
/// Registration of the Redis implementations of the middlewares. They need the Redis accessor of <c>Milvasoft.Caching.Redis</c>.
/// </summary>
public static class RedisMiddlewareServiceCollectionExtensions
{
    /// <summary>
    /// Uses <see cref="RedisIdempotencyStore"/> as <see cref="IIdempotencyStore"/>. It replaces a store registered before.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaRedisIdempotencyStore(this IServiceCollection services)
        => services.Replace(ServiceDescriptor.Scoped<IIdempotencyStore, RedisIdempotencyStore>());

    /// <summary>
    /// Uses <see cref="RedisSecurityStampStore"/> as <see cref="ISecurityStampStore"/>. It replaces a store registered before. The source and
    /// the options are registered with <c>AddMilvaSecurityStampValidation</c>.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaRedisSecurityStampStore(this IServiceCollection services)
        => services.Replace(ServiceDescriptor.Scoped<ISecurityStampStore, RedisSecurityStampStore>());

    /// <summary>
    /// Adds a policy for the ASP.NET Core rate limiting middleware that counts in Redis, per user or per address without a user. Use it with
    /// <c>[EnableRateLimiting(policyName)]</c> or <c>RequireRateLimiting(policyName)</c> and add <c>UseRateLimiter</c> to the pipeline.
    /// All endpoints with the policy share one limit. Rejected requests get 429 with <c>Retry-After</c>.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="policyName">Name of the policy, unique in the application. It is part of the Redis key.</param>
    /// <param name="configure">Sets the options. The limit and the window are required.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when an option is missing or out of its range.</exception>
    public static IServiceCollection AddMilvaRedisRateLimiter(this IServiceCollection services, string policyName, Action<RedisRateLimitPolicyOptions> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new RedisRateLimitPolicyOptions();

        configure(options);
        options.Validate();

        return services.AddMilvaCurrentUser()
                       .AddRateLimiter(limiter => limiter.AddPolicy(policyName, new RedisRateLimitPolicy(policyName, options)));
    }
}
