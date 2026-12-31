using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.Redis;
using Milvasoft.Middlewares.Redis.RateLimiting;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using StackExchange.Redis;
using System.Net;
using System.Security.Claims;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

/// <summary>
/// Settings that adapt the policy to an application with its own key format. <see cref="ApplicationContract"/> is such a configuration:
/// readable keys, windows that follow the clock, no limit without Redis.
/// </summary>
[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares.Redis rate limiting customization unit tests.")]
public class RedisRateLimitCustomizationTests
{
    private readonly FakeRateLimitRedis _redis = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public void Options_ShouldKeepTheDefaults()
    {
        // Act
        var options = new RedisRateLimitPolicyOptions();

        // Assert
        options.AlignWindowToClock.Should().BeFalse();
        options.KeyFactory.Should().BeNull();
        options.RejectedMessageKey.Should().BeNull();
        options.FailureBehavior.Should().Be(RateLimitFailureBehavior.UseLocalLimit);
    }

    [Theory]
    [InlineData("/users", "42", "app:rl:login:u:42")]
    [InlineData("/users", null, "app:rl:login:ip:203.0.113.9")]
    [InlineData("/users", "", "app:rl:login:ip:203.0.113.9")]
    [InlineData("/login", "42", "app:rl:login:ip:203.0.113.9")]
    public async Task ApplicationContract_ShouldCountWithTheKeyOfTheApplication(string path, string user, string expectedKey)
    {
        // Arrange
        await using var host = await StartAsync(ApplicationContract);

        // Act
        using var response = await SendAsync(host, path, user);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _redis.Counts.Keys.Should().Equal(expectedKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AlignWindowToClock_ShouldOnlyBeSentToRedisWhenEnabled(bool isAligned)
    {
        // Arrange
        RedisValue[] sentValues = null;
        _redis.Command = (_, values) =>
        {
            sentValues = values;
            return Task.FromResult(RedisResult.Create([(RedisValue)1, 0]));
        };
        await using var host = await StartAsync(o => o.AlignWindowToClock = isAligned);

        // Act
        using var response = await SendAsync(host, "/users", "42");

        // Assert
        sentValues.Should().Equal(isAligned ? [1, 60_000, 1, 1] : [1, 60_000, 1]);
    }

    [Fact]
    public async Task ApplicationContract_OverTheLimit_ShouldReturn429WithRetryAfter()
    {
        // Arrange
        await using var host = await StartAsync(ApplicationContract, services => services.AddMilvaExceptionHandling(o =>
        {
            o.ResponseCacheControl = null;
            o.ResponseWriter = (context, response) =>
            {
                response.Messages.ForEach(m => m.Key = string.Empty);
                return context.Response.WriteAsJsonAsync(response);
            };
        }));
        using var first = await SendAsync(host, "/users", "42");

        // Act
        using var second = await SendAsync(host, "/users", "42");

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        second.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(2));
        second.Headers.CacheControl.Should().BeNull();

        using var body = JsonDocument.Parse(await second.Content.ReadAsStringAsync(CancellationToken));
        body.RootElement.GetProperty("statusCode").GetInt32().Should().Be(429);
        body.RootElement.GetProperty("messages")[0].GetProperty("key").GetString().Should().BeEmpty();
        body.RootElement.GetProperty("messages")[0].GetProperty("message").GetString().Should().Be("TooManyRequests");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplicationContract_WhenRedisFails_ShouldAllowEveryRequest(bool isConnected)
    {
        // Arrange
        await using var host = await StartAsync(ApplicationContract);
        _redis.IsConnected = isConnected;
        _redis.Command = (_, _) => Task.FromException<RedisResult>(new TimeoutException());

        // Act
        using var first = await SendAsync(host, "/users", "42");
        using var second = await SendAsync(host, "/users", "42");

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RejectedMessageKey_ShouldReplaceTheMessageOfThePolicy()
    {
        // Arrange
        await using var host = await StartAsync(o => o.RejectedMessageKey = "TooManyLogins");
        using var first = await SendAsync(host, "/users", "42");

        // Act
        using var second = await SendAsync(host, "/users", "42");

        // Assert
        (await second.Content.ReadAsStringAsync(CancellationToken)).Should().Contain("TooManyLogins");
    }

    [Fact]
    public async Task KeyFactory_ThatReturnsNull_ShouldKeepTheDefaultKey()
    {
        // Arrange
        await using var host = await StartAsync(o => o.KeyFactory = _ => null);

        // Act
        using var response = await SendAsync(host, "/users", "42");

        // Assert
        _redis.Counts.Keys.Should().ContainSingle().Which.Should().MatchRegex("^app:rate-limit:test:[0-9a-f]{64}$");
    }

    // The same configuration is documented in docs/ai/middlewares-redis.md.
    private static void ApplicationContract(RedisRateLimitPolicyOptions options)
    {
        options.AlignWindowToClock = true;
        options.FailureBehavior = RateLimitFailureBehavior.Allow;
        options.KeyFactory = context =>
        {
            var isAnonymousEndpoint = context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() != null;
            var userId = isAnonymousEndpoint ? null : context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            return string.IsNullOrWhiteSpace(userId)
                ? $"rl:login:ip:{context.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.1"}"
                : $"rl:login:u:{userId}";
        };
    }

    private Task<MiddlewareTestHost> StartAsync(Action<RedisRateLimitPolicyOptions> configure, Action<IServiceCollection> configureServices = null)
        => MiddlewareTestHost.StartAsync(services =>
        {
            services.AddSingleton(_redis.Accessor);
            services.AddMilvaRedisRateLimiter("test", o =>
            {
                o.PermitLimit = 1;
                o.Window = TimeSpan.FromMinutes(1);
                configure(o);
            });
            configureServices?.Invoke(services);
        }, app =>
        {
            app.Use((context, next) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
                return next(context);
            });
            app.UseRateLimiter();
            app.MapGet("/users", () => "passed").RequireRateLimiting("test");
            app.MapGet("/login", () => "passed").RequireRateLimiting("test").WithMetadata(new AllowAnonymousAttribute());
        });

    private static async Task<HttpResponseMessage> SendAsync(MiddlewareTestHost host, string path, string user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (user != null)
            request.Headers.TryAddWithoutValidation(MiddlewareTestHost.UserHeader, user);

        return await host.Client.SendAsync(request, CancellationToken);
    }
}
