using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Identity.Accessor;

namespace Milvasoft.Identity.Builder;

/// <summary>
/// Registration of <see cref="ICurrentUser"/>.
/// </summary>
public static class CurrentUserServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="HttpContextCurrentUser"/> as scoped <see cref="ICurrentUser"/> and the http context accessor. An
    /// <see cref="ICurrentUser"/> registered before is kept.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Sets the claim types. When null, the defaults are used.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaCurrentUser(this IServiceCollection services, Action<CurrentUserOptions> configure = null)
    {
        var builder = services.AddOptions<CurrentUserOptions>();

        if (configure != null)
            builder.Configure(configure);

        services.AddHttpContextAccessor();
        services.TryAddScoped<ICurrentUser, HttpContextCurrentUser>();

        return services;
    }
}
