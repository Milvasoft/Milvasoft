using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Core.Exceptions;
using Milvasoft.Middlewares.ExceptionHandling;
using Milvasoft.Middlewares.ResponseTimeCalculator;
using Milvasoft.Middlewares.SecurityStamp;

namespace Milvasoft.Middlewares;

/// <summary>
/// Provides registration of milva middlewares.
/// </summary>
public static class MiddlewareExtensions
{
    /// <summary>
    /// Adds response time calculator.
    ///
    /// <para> Calculates response time and adds result to response headers. </para>
    /// </summary>
    /// <param name="builder"></param>
    /// <returns></returns>
    public static IApplicationBuilder UseMilvaResponseTimeCalculator(this IApplicationBuilder builder) => builder.UseMiddleware<MilvaResponseTimeCalculator>();

    /// <summary>
    /// Configures <see cref="ExceptionHandlingOptions"/> of the exception handling middleware.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Sets the options. When null, the defaults are used.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaExceptionHandling(this IServiceCollection services, Action<ExceptionHandlingOptions> configure = null)
    {
        var builder = services.AddOptions<ExceptionHandlingOptions>();

        if (configure != null)
            builder.Configure(configure);

        return services;
    }

    /// <summary>
    /// Adds <see cref="MilvaExceptionHandlingMiddleware"/> to the pipeline. It handles the exceptions of the middlewares added after it,
    /// so add it early.
    /// </summary>
    /// <param name="builder">Application builder.</param>
    /// <returns>The same application builder.</returns>
    public static IApplicationBuilder UseMilvaExceptionHandling(this IApplicationBuilder builder) => builder.UseMiddleware<MilvaExceptionHandlingMiddleware>();

    /// <summary>
    /// Adds <see cref="MilvaSecurityStampValidationMiddleware"/> to the pipeline. Add it after the exception handling, the authentication and
    /// the authorization middlewares and before the endpoints.
    /// </summary>
    /// <param name="builder">Application builder.</param>
    /// <returns>The same application builder.</returns>
    /// <exception cref="MilvaDeveloperException">Thrown when the services of the validation are not registered.</exception>
    public static IApplicationBuilder UseMilvaSecurityStampValidation(this IApplicationBuilder builder)
    {
        var registeredServices = builder.ApplicationServices.GetService<IServiceProviderIsService>();

        // Only the stores of the packages need a source.
        if (registeredServices != null && !(registeredServices.IsService(typeof(ISecurityStampStore))
                                            && (registeredServices.IsService(typeof(ISecurityStampSource)) || registeredServices.IsService(typeof(OwnSecurityStampStoreMarker)))))
            throw new MilvaDeveloperException($"Please register the security stamp validation with {nameof(SecurityStampServiceCollectionExtensions.AddMilvaSecurityStampValidation)}.");

        return builder.Use(next => ActivatorUtilities.CreateInstance<MilvaSecurityStampValidationMiddleware>(builder.ApplicationServices, next).InvokeWithRequestServicesAsync);
    }
}
