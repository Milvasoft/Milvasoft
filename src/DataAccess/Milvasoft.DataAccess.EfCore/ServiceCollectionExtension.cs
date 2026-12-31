using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Milvasoft.DataAccess.EfCore.RepositoryBase.Abstract;
using Milvasoft.DataAccess.EfCore.RepositoryBase.Concrete;

namespace Milvasoft.DataAccess.EfCore;

/// <summary>
/// Service collection extension for configuring milva specific context features.
/// </summary>
public static class ServiceCollectionExtension
{
    /// <summary>
    /// Adds required services to service collection for configuring milva specific context features.
    /// </summary>
    /// <param name="services"></param>
    /// <param name="dataAccessConfiguration"></param>
    /// <returns></returns>
    public static IServiceCollection ConfigureMilvaDataAccess(this IServiceCollection services, Action<DataAccessConfiguration> dataAccessConfiguration = null)
    {
        var config = new DataAccessConfiguration();

        dataAccessConfiguration?.Invoke(config);

        services.AddSingleton<IDataAccessConfiguration>(config);

        return services;
    }

    /// <summary>
    /// Adds required services to service collection for configuring milva specific context features.
    /// </summary>
    /// <param name="services"></param>
    /// <param name="configurationManager"></param>
    /// <returns></returns>
    /// <exception cref="MilvaDeveloperException">Thrown when the configuration section is missing or empty.</exception>
    public static IServiceCollection ConfigureMilvaDataAccess(this IServiceCollection services, IConfigurationManager configurationManager)
    {
        if (configurationManager == null)
            return services.ConfigureMilvaDataAccess(dataAccessConfiguration: null);

        var section = configurationManager.GetSection(DataAccessConfiguration.SectionName);

        var options = section.Get<DataAccessConfiguration>()
                      ?? throw new MilvaDeveloperException($"The '{DataAccessConfiguration.SectionName}' configuration section is missing or empty. Please add it or use the ConfigureMilvaDataAccess overload that takes an action.");

        services.AddOptions<DataAccessConfiguration>()
                        .Bind(section)
                        .ValidateDataAnnotations();

        services.ConfigureMilvaDataAccess(dataAccessConfiguration: (opt) =>
        {
            opt.DbContext = options.DbContext;
            opt.Repository = options.Repository;
            opt.Auditing = options.Auditing;
        });

        return services;
    }

    /// <summary>
    /// Adds required services to service collection for configuring milva specific context features.
    /// </summary>
    /// <param name="services"></param>
    /// <param name="postConfigureAction"></param>
    /// <returns></returns>
    public static IServiceCollection PostConfigureMilvaDataAccess(this IServiceCollection services, Action<DataAccessPostConfigureConfiguration> postConfigureAction)
    {
        if (postConfigureAction == null)
            throw new MilvaDeveloperException("Please provide post configure options.");

        if (!services.Any(s => s.ServiceType == typeof(IConfigureOptions<DataAccessConfiguration>)))
            throw new MilvaDeveloperException("Please configure options with ConfigureMilvaDataAccess() method before post configuring.");

        var config = new DataAccessPostConfigureConfiguration();

        postConfigureAction.Invoke(config);

        services.UpdateSingletonInstance<IDataAccessConfiguration>(opt =>
        {
            opt.DbContext.GetCurrentUserNameMethod = config.GetCurrentUserNameMethod ?? opt.DbContext.GetCurrentUserNameMethod;
        });

        services.PostConfigure<DataAccessConfiguration>(opt =>
        {
            opt.DbContext.GetCurrentUserNameMethod = config.GetCurrentUserNameMethod ?? opt.DbContext.GetCurrentUserNameMethod;
        });

        return services;
    }

    /// <summary>
    /// Registers <see cref="IMilvaDbContextBase"/> and <see cref="IContextRepository"/> for <typeparamref name="TContext"/>.
    /// </summary>
    /// <remarks>
    /// When <typeparamref name="TContext"/> is registered as scoped (AddDbContext, AddDbContextPool, AddDbContextFactory or a scoped factory delegate),
    /// <see cref="IMilvaDbContextBase"/> is the same instance as the <typeparamref name="TContext"/> of the scope.
    /// With another lifetime, or without a registration, a separate instance is created per scope, because the scope would dispose a singleton context.
    /// The order of this call and the context registration does not matter.
    /// </remarks>
    /// <typeparam name="TContext"></typeparam>
    /// <param name="services"></param>
    /// <returns></returns>
    public static IServiceCollection AddInjectedDbContext<TContext>(this IServiceCollection services) where TContext : DbContext, IMilvaDbContextBase
        => services.AddScoped<IMilvaDbContextBase>(sp => IsRegisteredAsScoped<TContext>(services) ? sp.GetRequiredService<TContext>() : ActivatorUtilities.CreateInstance<TContext>(sp))
                   .AddScoped<IContextRepository, ContextRepository<TContext>>();

    private static bool IsRegisteredAsScoped<TService>(IServiceCollection services)
        => services.LastOrDefault(s => !s.IsKeyedService && s.ServiceType == typeof(TService))?.Lifetime == ServiceLifetime.Scoped;
}
