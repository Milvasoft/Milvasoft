using Microsoft.AspNetCore.Http;

namespace Milvasoft.Middlewares.HealthChecks;

/// <summary>
/// Options of the health check endpoints.
/// </summary>
public class MilvaHealthCheckOptions
{
    /// <summary>
    /// Default tag of the readiness checks.
    /// </summary>
    public const string DefaultReadinessTag = "ready";

    /// <summary>
    /// Path of the liveness endpoint. It runs no check, it answers while the application serves requests.
    /// </summary>
    public string LivenessPath { get; set; } = "/health/live";

    /// <summary>
    /// Path of the readiness endpoint. It runs the checks tagged with <see cref="ReadinessTag"/>.
    /// </summary>
    public string ReadinessPath { get; set; } = "/health/ready";

    /// <summary>
    /// Tag of the checks the readiness endpoint runs.
    /// </summary>
    public string ReadinessTag { get; set; } = DefaultReadinessTag;

    /// <summary>
    /// Writes the descriptions of the checks to the response. Descriptions of checks that failed with an exception are never written.
    /// Keep it off unless the descriptions of all checks are safe to show.
    /// </summary>
    public bool IncludeDescriptions { get; set; }

    /// <summary>
    /// Lets the endpoints be called without authentication. Turn it off to add your own authorization to the returned group.
    /// </summary>
    public bool AllowAnonymous { get; set; } = true;

    /// <summary>
    /// Status code of the readiness endpoint when a check is degraded.
    /// </summary>
    public int DegradedStatusCode { get; set; } = StatusCodes.Status503ServiceUnavailable;
}
