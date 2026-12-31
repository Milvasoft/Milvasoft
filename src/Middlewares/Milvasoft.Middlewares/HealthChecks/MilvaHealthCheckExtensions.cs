using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Text.Json;

namespace Milvasoft.Middlewares.HealthChecks;

/// <summary>
/// Liveness and readiness endpoints.
/// </summary>
public static class MilvaHealthCheckExtensions
{
    private static readonly TimeSpan _defaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Adds a readiness check from a probe, for example whether a database accepts connections. The check is unhealthy when the probe
    /// returns false, throws or takes longer than <paramref name="timeout"/>.
    /// </summary>
    /// <param name="builder">Builder returned by <c>AddHealthChecks</c>.</param>
    /// <param name="name">Name of the check, shown in the response.</param>
    /// <param name="probe">Returns whether the dependency works. Gets the services of a scope of its own.</param>
    /// <param name="timeout">Longest duration of the probe, 5 seconds when null.</param>
    /// <param name="tag">Tag of the check, see <see cref="MilvaHealthCheckOptions.ReadinessTag"/>.</param>
    /// <returns>The same builder.</returns>
    public static IHealthChecksBuilder AddMilvaReadinessCheck(this IHealthChecksBuilder builder,
                                                              string name,
                                                              Func<IServiceProvider, CancellationToken, Task<bool>> probe,
                                                              TimeSpan? timeout = null,
                                                              string tag = MilvaHealthCheckOptions.DefaultReadinessTag)
    {
        ArgumentNullException.ThrowIfNull(probe);

        return builder.Add(new HealthCheckRegistration(name,
                                                       services => new ProbeHealthCheck(services, probe),
                                                       failureStatus: null,
                                                       tags: [tag],
                                                       timeout ?? _defaultTimeout));
    }

    /// <summary>
    /// Maps the liveness and readiness endpoints. Requires <c>services.AddHealthChecks()</c>. The response holds the status and duration
    /// and the status of each check, never exception messages or check data, unless a response writer is set in the options.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder. A route group adds its prefix to both paths, for example a versioned one.</param>
    /// <param name="configure">Sets the options. When null, the defaults are used.</param>
    /// <returns>The group of the two endpoints, for conventions such as rate limiting or a required host.</returns>
    public static RouteGroupBuilder MapMilvaHealthChecks(this IEndpointRouteBuilder endpoints, Action<MilvaHealthCheckOptions> configure = null)
    {
        var options = new MilvaHealthCheckOptions();

        configure?.Invoke(options);

        var group = endpoints.MapGroup(string.Empty);

        group.MapHealthChecks(options.LivenessPath, CreateOptions(options, _ => false, options.LivenessResponseWriter));
        group.MapHealthChecks(options.ReadinessPath, CreateOptions(options, check => check.Tags.Contains(options.ReadinessTag), options.ReadinessResponseWriter));

        if (options.AllowAnonymous)
            group.AllowAnonymous();

        return group;
    }

    private static HealthCheckOptions CreateOptions(MilvaHealthCheckOptions options,
                                                    Func<HealthCheckRegistration, bool> predicate,
                                                    Func<HttpContext, HealthReport, Task> responseWriter) => new()
    {
        Predicate = predicate,
        ResultStatusCodes =
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = options.DegradedStatusCode,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
        },
        ResponseWriter = responseWriter ?? ((context, report) => WriteAsync(context, report, options))
    };

    private static Task WriteAsync(HttpContext context, HealthReport report, MilvaHealthCheckOptions options)
    {
        var body = new
        {
            Status = report.Status.ToString(),
            DurationMs = (long)report.TotalDuration.TotalMilliseconds,
            Checks = report.Entries.ToDictionary(entry => entry.Key, entry =>
            {
                var check = new Dictionary<string, string> { ["status"] = entry.Value.Status.ToString() };

                // The description of a check that threw is the message of the exception.
                if (options.IncludeDescriptions && entry.Value.Exception == null && entry.Value.Description != null)
                    check["description"] = entry.Value.Description;

                return check;
            })
        };

        return context.Response.WriteAsJsonAsync(body, JsonSerializerOptions.Web, context.RequestAborted);
    }

    private sealed class ProbeHealthCheck(IServiceProvider services, Func<IServiceProvider, CancellationToken, Task<bool>> probe) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            // WaitAsync applies the timeout also to probes that ignore the token.
            var isHealthy = await probe(services, cancellationToken).WaitAsync(cancellationToken);

            return isHealthy ? HealthCheckResult.Healthy() : new HealthCheckResult(context.Registration.FailureStatus);
        }
    }
}
