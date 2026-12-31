using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Core.Abstractions;
using Milvasoft.Core.Logging;
using Milvasoft.Core.Utils;

namespace Milvasoft.Core;

/// <summary>
/// <see cref="IServiceCollection"/> extension for adding milva core components.
/// </summary>
public static class ServiceCollectionExtension
{
    /// <summary>
    /// It configures the Lazy implementation to work with the dependency injection container.
    /// </summary>
    /// <param name="services"></param>
    /// <returns></returns>
    public static IServiceCollection AddMilvaLazy(this IServiceCollection services) => services.AddTransient(typeof(Lazy<>), typeof(MilvaLazy<>));

    /// <summary>
    /// Adds <see cref="MilvaDefaultLogger"/> as singleton <see cref="IMilvaLogger"/> when no <see cref="IMilvaLogger"/> is registered yet.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaDefaultLogger(this IServiceCollection services)
    {
        services.AddLogging();
        services.TryAddSingleton<IMilvaLogger, MilvaDefaultLogger>();

        return services;
    }
}
