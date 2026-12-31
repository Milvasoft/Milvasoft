using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Identity.Builder;

namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// Registration of the security stamp validation.
/// </summary>
public static class SecurityStampServiceCollectionExtensions
{
    /// <summary>
    /// Adds <typeparamref name="TSource"/> as scoped, <see cref="ISecurityStampStore"/> with an in-memory cache and the current user. A store
    /// registered before is kept.
    /// </summary>
    /// <typeparam name="TSource">Reads the stamps from the data store of the application.</typeparam>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Sets the options. When null, the defaults are used.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaSecurityStampValidation<TSource>(this IServiceCollection services, Action<SecurityStampOptions> configure = null)
        where TSource : class, ISecurityStampSource
    {
        var builder = services.AddOptions<SecurityStampOptions>();

        if (configure != null)
            builder.Configure(configure);

        builder.Validate(o => !string.IsNullOrWhiteSpace(o.StampClaimType) && o.CacheDuration >= TimeSpan.Zero,
                         $"{nameof(SecurityStampOptions)}: the claim type must be set and the cache duration must not be negative.")
               .ValidateOnStart();

        services.AddScoped<ISecurityStampSource, TSource>();
        services.TryAddSingleton(provider => new SecurityStampCache(provider.GetService<TimeProvider>() ?? TimeProvider.System));
        services.TryAddScoped<ISecurityStampStore, InMemorySecurityStampStore>();

        return services.AddMilvaCurrentUser();
    }
}
