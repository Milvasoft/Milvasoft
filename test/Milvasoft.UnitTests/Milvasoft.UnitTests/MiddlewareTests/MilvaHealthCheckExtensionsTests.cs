using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Milvasoft.Middlewares.HealthChecks;
using System.Net;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares health check unit tests.")]
public class MilvaHealthCheckExtensionsTests
{
    private sealed class Dependency
    {
        public bool IsUp { get; } = true;
    }

    [Fact]
    public async Task Liveness_ShouldNotRunAnyCheck()
    {
        // Arrange
        var callCount = 0;

        // Act
        var (status, body) = await GetAsync("/health/live", checks => checks.AddMilvaReadinessCheck("db", (_, _) =>
        {
            callCount++;
            return Task.FromResult(false);
        }));

        // Assert
        status.Should().Be(HttpStatusCode.OK);
        callCount.Should().Be(0);
        body.GetProperty("status").GetString().Should().Be("Healthy");
        body.GetProperty("checks").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public async Task Readiness_WithHealthyProbe_ShouldResolveScopedServicesAndReturn200()
    {
        // Act
        var (status, body) = await GetAsync("/health/ready",
                                            checks => checks.AddMilvaReadinessCheck("Primary DB", (services, _) => Task.FromResult(services.GetRequiredService<Dependency>().IsUp)));

        // Assert
        status.Should().Be(HttpStatusCode.OK);
        body.GetProperty("checks").GetProperty("Primary DB").GetProperty("status").GetString().Should().Be("Healthy");
    }

    [Theory]
    [InlineData("false")]
    [InlineData("throw")]
    [InlineData("hang")]
    public async Task Readiness_WithFailingProbe_ShouldReturn503WithoutDetails(string failure)
    {
        // Arrange
        var never = new TaskCompletionSource<bool>();

        // Act
        var (status, body) = await GetAsync("/health/ready",
                                            checks => checks.AddMilvaReadinessCheck("db", (_, _) => failure switch
                                            {
                                                "false" => Task.FromResult(false),
                                                "throw" => throw new InvalidOperationException("Host=secret-host"),
                                                _ => never.Task
                                            }, TimeSpan.FromMilliseconds(100)),
                                            o => o.IncludeDescriptions = true);

        // Assert
        status.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.GetRawText().Should().NotContain("secret-host");
        body.GetProperty("checks").GetProperty("db").EnumerateObject().Select(p => p.Name).Should().Equal("status");
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "safe text")]
    public async Task Readiness_ShouldWriteDescriptionsOnlyWhenEnabled(bool includeDescriptions, string expected)
    {
        // Act
        var (_, body) = await GetAsync("/health/ready",
                                       checks => checks.AddCheck("own", () => HealthCheckResult.Healthy("safe text", new Dictionary<string, object> { ["key"] = "data-value" }), tags: ["ready"]),
                                       o => o.IncludeDescriptions = includeDescriptions);

        // Assert
        var check = body.GetProperty("checks").GetProperty("own");
        (check.TryGetProperty("description", out var description) ? description.GetString() : null).Should().Be(expected);
        body.GetRawText().Should().NotContain("data-value");
    }

    [Theory]
    [InlineData(null, HttpStatusCode.ServiceUnavailable)]
    [InlineData(200, HttpStatusCode.OK)]
    public async Task Readiness_WithDegradedCheck_ShouldUseTheConfiguredStatusCode(int? configured, HttpStatusCode expected)
    {
        // Act
        var (status, body) = await GetAsync("/health/ready",
                                            checks => checks.AddCheck("own", () => HealthCheckResult.Degraded(), tags: ["ready"]),
                                            o => o.DegradedStatusCode = configured ?? o.DegradedStatusCode);

        // Assert
        status.Should().Be(expected);
        body.GetProperty("status").GetString().Should().Be("Degraded");
    }

    [Fact]
    public async Task Readiness_ShouldRunOnlyTaggedChecks()
    {
        // Act
        var (status, body) = await GetAsync("/ready",
                                            checks => checks.AddCheck("untagged", () => HealthCheckResult.Unhealthy())
                                                            .AddMilvaReadinessCheck("tagged", (_, _) => Task.FromResult(true), tag: "deploy"),
                                            o =>
                                            {
                                                o.ReadinessPath = "/ready";
                                                o.ReadinessTag = "deploy";
                                            });

        // Assert
        status.Should().Be(HttpStatusCode.OK);
        body.GetProperty("checks").EnumerateObject().Select(p => p.Name).Should().Equal("tagged");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MapMilvaHealthChecks_ShouldAllowAnonymousByOption(bool allowAnonymous)
    {
        // Arrange
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore();
        builder.Services.AddRouting();
        builder.Services.AddHealthChecks();
        await using var app = builder.Build();

        // Act
        app.MapMilvaHealthChecks(o => o.AllowAnonymous = allowAnonymous);

        // Assert
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).ToList();
        endpoints.Should().HaveCount(2);
        endpoints.Should().OnlyContain(e => e.Metadata.Any(m => m is IAllowAnonymous) == allowAnonymous);
    }

    [Theory]
    [InlineData("GET", "/api/v1.0/healthcheck", true, HttpStatusCode.OK, "Ok")]
    [InlineData("GET", "/api/v1.0/healthcheck", false, HttpStatusCode.OK, "Ok")]
    [InlineData("GET", "/api/v1.0/healthcheck/ready", true, HttpStatusCode.OK, """{"status":"Healthy","checks":{"redis":{"status":"Healthy","description":"PING 1 ms"}}}""")]
    [InlineData("GET", "/api/v1.0/healthcheck/ready", false, HttpStatusCode.ServiceUnavailable, """{"status":"Unhealthy","checks":{"redis":{"status":"Unhealthy","description":"The Redis check failed."}}}""")]
    [InlineData("GET", "/health/ready", true, HttpStatusCode.NotFound, "")]
    [InlineData("POST", "/api/v1.0/healthcheck", true, HttpStatusCode.MethodNotAllowed, "")]
    public async Task MapMilvaHealthChecks_OnAVersionedGroupWithResponseWriters_ShouldUseTheirPathsAndBodies(string method, string path, bool isUp, HttpStatusCode expectedStatus, string expectedBody)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await StartAsync(checks => checks.AddCheck("redis",
                                                                         () => isUp ? HealthCheckResult.Healthy("PING 1 ms")
                                                                                    : HealthCheckResult.Unhealthy("The Redis check failed.", new InvalidOperationException("secret-host")),
                                                                         tags: ["ready"]),
                                               endpoints => endpoints.MapGroup("api/v{version}").MapMilvaHealthChecks(o =>
                                               {
                                                   o.LivenessPath = "healthcheck";
                                                   o.ReadinessPath = "healthcheck/ready";
                                                   o.LivenessResponseWriter = (context, _) => context.Response.WriteAsync("Ok");
                                                   o.ReadinessResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
                                                   {
                                                       Status = report.Status.ToString(),
                                                       Checks = report.Entries.ToDictionary(e => e.Key, e => new { Status = e.Value.Status.ToString(), e.Value.Description })
                                                   });
                                               }).WithMetadata(new HttpMethodMetadata(["GET"])));
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        using var response = await client.SendAsync(request, cancellationToken);

        // Assert
        response.StatusCode.Should().Be(expectedStatus);
        (await response.Content.ReadAsStringAsync(cancellationToken)).Should().Be(expectedBody);
    }

    private static async Task<WebApplication> StartAsync(Action<IHealthChecksBuilder> checks, Action<IEndpointRouteBuilder> map)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.Services.AddScoped<Dependency>();
        checks(builder.Services.AddHealthChecks());

        var app = builder.Build();

        map(app);

        await app.StartAsync(TestContext.Current.CancellationToken);

        return app;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(string path,
                                                                                  Action<IHealthChecksBuilder> checks,
                                                                                  Action<MilvaHealthCheckOptions> configure = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var app = await StartAsync(checks, endpoints => endpoints.MapMilvaHealthChecks(configure));

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var response = await client.GetAsync(path, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        return (response.StatusCode, document.RootElement.Clone());
    }
}
