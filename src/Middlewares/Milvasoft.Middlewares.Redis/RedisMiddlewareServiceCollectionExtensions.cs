using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.Middlewares.Redis.Idempotency;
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
}
