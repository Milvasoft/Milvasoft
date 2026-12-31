using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.Redis;
using Milvasoft.Middlewares.Redis.RateLimiting;
using Milvasoft.MultiTenancy.Options;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using System.Net;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares.Redis rate limiting policy unit tests.")]
public class RedisRateLimitPolicyTests
{
    private const string _addressHeader = "Test-Address";

    private readonly FakeRateLimitRedis _redis = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Request_OverTheLimit_ShouldGet429WithRetryAfterInTheEnvelope()
    {
        // Arrange
        await using var host = await StartAsync();
        using var first = await SendAsync(host, "1");

        // Act
        using var second = await SendAsync(host, "1");

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        second.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(2));
        second.Headers.CacheControl.NoStore.Should().BeTrue();

        using var body = JsonDocument.Parse(await second.Content.ReadAsStringAsync(CancellationToken));
        body.RootElement.GetProperty("isSuccess").GetBoolean().Should().BeFalse();
        body.RootElement.GetProperty("statusCode").GetInt32().Should().Be(429);
        body.RootElement.GetProperty("messages")[0].GetProperty("key").GetString().Should().Be("TooManyRequests");
    }

    [Fact]
    public async Task Request_WhenTheWindowIsAlmostOver_ShouldNotGetRetryAfterZero()
    {
        // Arrange
        _redis.RemainingMilliseconds = 0;
        await using var host = await StartAsync();
        using var first = await SendAsync(host, "1");

        // Act
        using var second = await SendAsync(host, "1");

        // Assert
        second.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Request_OverTheLimit_ShouldUseTheResponseWriterOfTheApplication()
    {
        // Arrange
        await using var host = await StartAsync(configureServices: services => services.AddMilvaExceptionHandling(o => o.ResponseWriter = (context, response) => context.Response.WriteAsync($"custom {response.StatusCode}")));
        using var first = await SendAsync(host, "1");

        // Act
        using var second = await SendAsync(host, "1");

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await second.Content.ReadAsStringAsync(CancellationToken)).Should().Be("custom 429");
    }

    [Theory]
    // Users have their own limit at every address.
    [InlineData("1", "10.0.0.1", "1", "10.0.0.2", true)]
    [InlineData("1", "10.0.0.1", "2", "10.0.0.1", false)]
    // A user id cannot be used to count for an address.
    [InlineData("10.0.0.1", "10.0.0.2", null, "10.0.0.1", false)]
    // Without a user or a user id the address counts.
    [InlineData(null, "10.0.0.1", null, "10.0.0.1", true)]
    [InlineData(null, "10.0.0.1", null, "10.0.0.2", false)]
    [InlineData("", "10.0.0.1", null, "10.0.0.1", true)]
    [InlineData(null, "10.0.0.1", null, "::ffff:10.0.0.1", true)]
    // IPv6 clients are networks of 64 bits.
    [InlineData(null, "2001:db8:1:2::1", null, "2001:db8:1:2:ffff:ffff:ffff:ffff", true)]
    [InlineData(null, "2001:db8:1:2::1", null, "2001:db8:1:3::1", false)]
    [InlineData(null, "fe80::1%3", null, "fe80::2%4", true)]
    // Connections without an address share one limit.
    [InlineData(null, "", null, "", true)]
    public async Task Requests_ShouldBeCountedPerUserOrAddress(string firstUser, string firstAddress, string secondUser, string secondAddress, bool isShared)
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, firstUser, firstAddress);
        using var second = await SendAsync(host, secondUser, secondAddress);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(isShared ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(128, "2001:db8::1", "2001:db8::2", false)]
    [InlineData(48, "2001:db8:1:2::1", "2001:db8:1:3::1", true)]
    [InlineData(60, "2001:db8:1:20::1", "2001:db8:1:2f::1", true)]
    [InlineData(60, "2001:db8:1:20::1", "2001:db8:1:30::1", false)]
    public async Task Ipv6PrefixLength_ShouldBeUsed(int prefixLength, string firstAddress, string secondAddress, bool isShared)
    {
        // Arrange
        await using var host = await StartAsync(o => o.Ipv6PrefixLength = prefixLength);

        // Act
        using var first = await SendAsync(host, null, firstAddress);
        using var second = await SendAsync(host, null, secondAddress);

        // Assert
        second.StatusCode.Should().Be(isShared ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
    }

    [Fact]
    public async Task Request_WithForwardedHeader_ShouldNotGetAnotherLimit()
    {
        // Arrange
        await using var host = await StartAsync();
        using var first = await SendAsync(host, null);

        // Act
        using var second = await SendAsync(host, null, headers: ("X-Forwarded-For", "1.2.3.4"));

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Users_WithTheSameIdInOtherTenants_ShouldHaveTheirOwnLimits()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, "1", headers: (MiddlewareTestHost.ClaimHeader, $"{TenantResolutionOptions.DefaultTenantClaimType}=a"));
        using var second = await SendAsync(host, "1", headers: (MiddlewareTestHost.ClaimHeader, $"{TenantResolutionOptions.DefaultTenantClaimType}=b"));

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PartitionByAddressOnly_ShouldIgnoreTheUser()
    {
        // Arrange
        await using var host = await StartAsync(o => o.PartitionByAddressOnly = true);

        // Act
        using var first = await SendAsync(host, "1");
        using var second = await SendAsync(host, "2");

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task PartitionKeyResolver_ShouldReplaceTheDefaultUnlessItReturnsNull()
    {
        // Arrange
        await using var host = await StartAsync(o => o.PartitionKeyResolver = context => context.User.HasClaim("shared", "yes") ? "shared" : null);

        // Act
        using var first = await SendAsync(host, "1", headers: (MiddlewareTestHost.ClaimHeader, "shared=yes"));
        using var second = await SendAsync(host, "2", headers: (MiddlewareTestHost.ClaimHeader, "shared=yes"));
        using var third = await SendAsync(host, "3");

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        third.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Key_WithVeryLongUserId_ShouldHaveAFixedLengthAndNotContainTheId()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var response = await SendAsync(host, new string('x', 10_000));

        // Assert
        _redis.Counts.Keys.Should().ContainSingle().Which.Should().MatchRegex("^app:rate-limit:test:[0-9a-f]{64}$");
    }

    [Fact]
    public async Task Reject_WhenRedisIsDisconnected_ShouldAnswer503()
    {
        // Arrange
        await using var host = await StartAsync(o => o.FailureBehavior = RateLimitFailureBehavior.Reject);
        _redis.IsConnected = false;

        // Act
        using var response = await SendAsync(host, "1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(1));
        (await response.Content.ReadAsStringAsync(CancellationToken)).Should().Contain("RateLimiterUnavailable");
    }

    [Fact]
    public async Task DefaultFailureBehavior_WhenRedisIsDisconnected_ShouldKeepTheLimitOnTheServer()
    {
        // Arrange
        await using var host = await StartAsync();
        _redis.IsConnected = false;

        // Act
        using var first = await SendAsync(host, "1");
        using var second = await SendAsync(host, "1");

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(0, 60, 64)]
    [InlineData(1, 0, 64)]
    [InlineData(1, 60, 0)]
    [InlineData(1, 60, 129)]
    public void AddMilvaRedisRateLimiter_WithInvalidOptions_ShouldThrow(int limit, int windowSeconds, int prefixLength)
    {
        // Act
        var act = () => new ServiceCollection().AddMilvaRedisRateLimiter("test", o =>
        {
            o.PermitLimit = limit;
            o.Window = TimeSpan.FromSeconds(windowSeconds);
            o.Ipv6PrefixLength = prefixLength;
        });

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private Task<MiddlewareTestHost> StartAsync(Action<RedisRateLimitPolicyOptions> configure = null, Action<IServiceCollection> configureServices = null)
        => MiddlewareTestHost.StartAsync(services =>
        {
            services.AddSingleton(_redis.Accessor);
            services.AddMilvaRedisRateLimiter("test", o =>
            {
                o.PermitLimit = 1;
                o.Window = TimeSpan.FromMinutes(1);
                configure?.Invoke(o);
            });
            configureServices?.Invoke(services);
        }, app =>
        {
            app.Use((context, next) =>
            {
                if (context.Request.Headers.TryGetValue(_addressHeader, out var address))
                    context.Connection.RemoteIpAddress = string.IsNullOrEmpty(address) ? null : IPAddress.Parse(address.ToString());

                return next(context);
            });
            app.UseRateLimiter();
            app.MapGet("/", () => "passed").RequireRateLimiting("test");
        });

    private static async Task<HttpResponseMessage> SendAsync(MiddlewareTestHost host, string userId, string address = null, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");

        if (userId != null)
            request.Headers.TryAddWithoutValidation(MiddlewareTestHost.UserHeader, userId);

        if (address != null)
            request.Headers.TryAddWithoutValidation(_addressHeader, address);

        foreach (var (name, value) in headers)
            request.Headers.TryAddWithoutValidation(name, value);

        return await host.Client.SendAsync(request, CancellationToken);
    }
}
