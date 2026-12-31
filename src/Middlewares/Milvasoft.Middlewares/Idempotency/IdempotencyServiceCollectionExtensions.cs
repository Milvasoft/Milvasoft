using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Identity.Builder;

namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// Registration of the services of <see cref="MilvaIdempotentAttribute"/>.
/// </summary>
public static class IdempotencyServiceCollectionExtensions
{
    /// <summary>
    /// Adds the options and the current user. A store must be registered too.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Sets the options. When null, the defaults are used.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaIdempotency(this IServiceCollection services, Action<IdempotencyOptions> configure = null)
    {
        var builder = services.AddOptions<IdempotencyOptions>();

        if (configure != null)
            builder.Configure(configure);

        builder.Validate(o => !string.IsNullOrWhiteSpace(o.HeaderName) && o.MaxKeyLength > 0 && o.MaxResponseBodySize >= 0,
                         $"{nameof(IdempotencyOptions)}: the header name must be set and the limits must not be negative.")
               .Validate(o => o.ReservationDuration > TimeSpan.Zero && o.RetentionPeriod > TimeSpan.Zero && o.RetryAfter >= TimeSpan.Zero,
                         $"{nameof(IdempotencyOptions)}: the durations must be positive.")
               .Validate(o => o.KeyReusedStatusCode is >= 400 and < 500 && o.InProgressStatusCode is >= 400 and < 500,
                         $"{nameof(IdempotencyOptions)}: the status codes must be client errors (4xx).")
               .ValidateOnStart();

        return services.AddMilvaCurrentUser();
    }

    /// <summary>
    /// Adds <see cref="InMemoryIdempotencyStore"/> as singleton, if there is no store yet. Only for applications that run on a single server.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaInMemoryIdempotencyStore(this IServiceCollection services)
    {
        services.TryAddSingleton<IIdempotencyStore>(provider => new InMemoryIdempotencyStore(provider.GetService<TimeProvider>()));

        return services;
    }
}
