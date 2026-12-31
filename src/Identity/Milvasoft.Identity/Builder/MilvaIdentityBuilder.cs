using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Core.Utils;
using Milvasoft.Identity.Abstract;
using Milvasoft.Identity.Concrete;
using Milvasoft.Identity.Concrete.Entity;
using Milvasoft.Identity.Concrete.Options;
using Milvasoft.Identity.TokenProvider.AuthToken;

namespace Milvasoft.Identity.Builder;

/// <summary>
/// Implements the standard Identity password hashing.
/// </summary>
public class MilvaIdentityBuilder<TUser, TKey> where TUser : MilvaUser<TKey> where TKey : IEquatable<TKey>
{
    private readonly IServiceCollection _services;
    private readonly IConfigurationManager _configurationManager;
    private bool _optionsConfiguredFromConfigurationManager = false;

    /// <summary>
    /// Configured identity options.
    /// </summary>
    public MilvaIdentityOptions IdentityOptions { get; private set; }

    /// <summary>
    /// Creates new instance of <see cref="MilvaIdentityBuilder{TUser, TKey}"/>.
    /// Registers the password hasher, data protection and, when it is not registered yet, <see cref="MilvaLazy{T}"/> for <see cref="Lazy{T}"/>.
    /// </summary>
    /// <param name="services"></param>
    /// <param name="configurationManager"></param>
    public MilvaIdentityBuilder(IServiceCollection services, IConfigurationManager configurationManager)
    {
        // Hasher options come from the registered MilvaIdentityOptions (Password.Hasher), not from IOptions<MilvaPasswordHasherOptions>.
        services.AddScoped<IMilvaPasswordHasher>(sp => new MilvaPasswordHasher(sp.GetService<MilvaIdentityOptions>()?.Password?.Hasher));
        services.AddDataProtection();
        // MilvaUserManager takes its dependencies as Lazy<T>. An existing AddMilvaLazy registration is kept.
        services.TryAddTransient(typeof(Lazy<>), typeof(MilvaLazy<>));
        _services = services;
        _configurationManager = configurationManager;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <returns></returns>
    public MilvaIdentityBuilder<TUser, TKey> WithDefaultUserManager()
    {
        _services.AddScoped<IMilvaUserManager<TUser, TKey>, MilvaUserManager<TUser, TKey>>();

        return this;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <returns></returns>
    public MilvaIdentityBuilder<TUser, TKey> WithDefaultTokenManager()
    {
        _services.AddScoped<IMilvaTokenManager, MilvaTokenManager>();

        return this;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <returns></returns>
    public MilvaIdentityBuilder<TUser, TKey> WithUserManager<TUserManager>() where TUserManager : class, IMilvaUserManager<TUser, TKey>
    {
        _services.AddScoped<IMilvaUserManager<TUser, TKey>, TUserManager>();

        return this;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <returns></returns>
    public MilvaIdentityBuilder<TUser, TKey> WithTokenManager<TTokenManager>() where TTokenManager : class, IMilvaTokenManager
    {
        _services.AddScoped<IMilvaTokenManager, TTokenManager>();

        return this;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <param name="identityOptions">An action to configure the <see cref="MilvaIdentityOptions"/>.</param>
    /// <returns></returns>
    /// <exception cref="MilvaDeveloperException">Thrown when the action is null or it does not set the token validation parameters.</exception>
    public MilvaIdentityBuilder<TUser, TKey> WithOptions(Action<MilvaIdentityOptions> identityOptions)
    {
        if (identityOptions == null)
            throw new MilvaDeveloperException("Please provide identity options.");

        var config = new MilvaIdentityOptions();

        identityOptions.Invoke(config);

        SetIssuerSigningKey(config);

        _services.AddSingleton(config);

        IdentityOptions = config;

        return this;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <returns></returns>
    /// <exception cref="MilvaDeveloperException">Thrown when the configuration section or its token validation parameters are missing.</exception>
    public MilvaIdentityBuilder<TUser, TKey> WithOptions()
    {
        if (_configurationManager == null)
            return WithOptions(identityOptions: null);

        var section = _configurationManager.GetSection(MilvaIdentityOptions.SectionName);

        var options = section.Get<MilvaIdentityOptions>()
                      ?? throw new MilvaDeveloperException($"The '{MilvaIdentityOptions.SectionName}' configuration section is missing or empty. Please add it or use the WithOptions overload that takes an action.");

        SetIssuerSigningKey(options);

        _services.AddOptions<MilvaIdentityOptions>()
                 .Bind(section)
                 .ValidateDataAnnotations();

        _services.PostConfigure<MilvaIdentityOptions>(opt =>
        {
            opt.Token.TokenValidationParameters.IssuerSigningKey = options.Token.TokenValidationParameters.IssuerSigningKey;
        });

        WithOptions(identityOptions: (opt) =>
        {
            opt.User = options.User;
            opt.Password = options.Password;
            opt.Lockout = options.Lockout;
            opt.SignIn = options.SignIn;
            opt.Token = options.Token;
        });

        _optionsConfiguredFromConfigurationManager = true;

        return this;
    }

    /// <summary>
    /// Adds and configures the identity system for the specified User and Role types.
    /// </summary>
    /// <returns></returns>
    public MilvaIdentityBuilder<TUser, TKey> PostConfigureIdentityOptions(Action<MilvaIdentityPostConfigureOptions> setupAction)
    {
        if (setupAction == null)
            throw new MilvaDeveloperException("Please provide post configure options.");

        if (!_optionsConfiguredFromConfigurationManager)
            throw new MilvaDeveloperException("Please configure options with WithOptions() builder method before post configuring.");

        var config = new MilvaIdentityPostConfigureOptions();

        setupAction.Invoke(config);

        _services.UpdateSingletonInstance<MilvaIdentityOptions>(opt =>
        {
            opt.Password.Hasher.RandomNumberGenerator = config.RandomNumberGenerator ?? opt.Password.Hasher.RandomNumberGenerator;
        });

        _services.PostConfigure<MilvaIdentityOptions>(opt =>
        {
            opt.Password.Hasher.RandomNumberGenerator = config.RandomNumberGenerator ?? opt.Password.Hasher.RandomNumberGenerator;
        });

        return this;
    }

    /// <summary>
    /// Sets the issuer signing key of the token validation parameters from the configured key.
    /// </summary>
    /// <param name="options"></param>
    /// <exception cref="MilvaDeveloperException">Thrown when the token options or the token validation parameters are not configured.</exception>
    private static void SetIssuerSigningKey(MilvaIdentityOptions options)
    {
        if (options.Token == null)
            throw new MilvaDeveloperException("Please configure Token of the identity options.");

        if (options.Token.TokenValidationParameters == null)
            throw new MilvaDeveloperException("Please configure Token.TokenValidationParameters of the identity options.");

        options.Token.TokenValidationParameters.IssuerSigningKey = options.Token.GetSecurityKey();
    }
}
