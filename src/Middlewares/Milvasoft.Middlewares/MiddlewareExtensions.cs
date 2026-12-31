using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Middlewares.ExceptionHandling;
using Milvasoft.Middlewares.ResponseTimeCalculator;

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
}
