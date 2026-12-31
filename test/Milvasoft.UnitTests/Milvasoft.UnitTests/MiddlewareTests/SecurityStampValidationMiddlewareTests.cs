using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Milvasoft.Core.Exceptions;
using Milvasoft.Identity.Accessor;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.SecurityStamp;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using Moq;
using System.Net;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares security stamp validation unit tests.")]
public class SecurityStampValidationMiddlewareTests
{
    private readonly TestSecurityStampSource _source = new();

    public SecurityStampValidationMiddlewareTests()
    {
        _source.Stamps["1"] = "stamp-1";
        _source.Stamps["2"] = "stamp-2";
        _source.Stamps["without-stamp"] = "";
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Request_WithTheCurrentStamp_ShouldPass()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        var status = await SendAsync(host, "1", "stamp-1");

        // Assert
        status.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("1", "old")]
    [InlineData("1", "STAMP-1")]
    [InlineData("1", "stamp-")]
    [InlineData("1", "stamp-11")]
    [InlineData("1", "")]
    [InlineData("1", null)]
    [InlineData("1", "stamp-2")]
    [InlineData("2", "stamp-1")]
    [InlineData("unknown", "stamp-1")]
    [InlineData("without-stamp", "")]
    [InlineData("", "stamp-1")]
    [InlineData(" ", "stamp-1")]
    public async Task Request_WithoutTheCurrentStampOfTheUser_ShouldBeRejected(string userId, string stamp)
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        var status = await SendAsync(host, userId, stamp);

        // Assert
        status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Request_WithVeryLongStamp_ShouldBeRejected()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        var status = await SendAsync(host, "1", new string('a', 20_000));

        // Assert
        status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Request_WithoutUser_ShouldPassWithoutReadingTheSource()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        var status = await SendAsync(host, null, null);

        // Assert
        status.Should().Be(HttpStatusCode.OK);
        _source.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Request_WhenTheSourceFails_ShouldBeRejectedWith503()
    {
        // Arrange
        await using var host = await StartAsync();
        _source.AfterRead = _ => throw new InvalidOperationException("secret detail");

        // Act
        using var request = CreateRequest("/", "1", "stamp-1");
        using var response = await host.Client.SendAsync(request, CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(CancellationToken)).Should().NotContain("secret detail").And.NotContain("passed");
    }

    [Fact]
    public async Task Request_WhenTheSourceTimesOut_ShouldBeRejectedWith503()
    {
        // Arrange
        await using var host = await StartAsync();
        _source.AfterRead = _ => throw new TaskCanceledException();

        // Act
        var status = await SendAsync(host, "1", "stamp-1");

        // Assert
        status.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Request_AfterTheStampChanged_ShouldBeRejectedFromTheInvalidationOn()
    {
        // Arrange
        await using var host = await StartAsync();
        await SendAsync(host, "1", "stamp-1");
        _source.Stamps["1"] = "stamp-3";

        // Act
        var cached = await SendAsync(host, "1", "stamp-1");
        await host.InvalidateAsync("1");
        var old = await SendAsync(host, "1", "stamp-1");
        var current = await SendAsync(host, "1", "stamp-3");
        var otherUser = await SendAsync(host, "2", "stamp-2");

        // Assert
        cached.Should().Be(HttpStatusCode.OK);
        old.Should().Be(HttpStatusCode.Unauthorized);
        current.Should().Be(HttpStatusCode.OK);
        otherUser.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RejectMissingStamp_WhenOff_ShouldOnlyAcceptAMissingClaim()
    {
        // Arrange
        await using var host = await StartAsync(o => o.RejectMissingStamp = false);

        // Act & Assert
        (await SendAsync(host, "1", null)).Should().Be(HttpStatusCode.OK);
        (await SendAsync(host, "1", "")).Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(host, "1", "old")).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task IsExempt_ShouldOnlySkipTheRequestsItReturnsTrueFor()
    {
        // Arrange
        await using var host = await StartAsync(o => o.IsExempt = context => context.Request.Path == "/login");

        // Act & Assert
        (await SendAsync(host, "1", "old", "/login")).Should().Be(HttpStatusCode.OK);
        (await SendAsync(host, "1", "old")).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StampClaimType_ShouldBeUsed()
    {
        // Arrange
        await using var host = await StartAsync(o => o.StampClaimType = "sst");

        // Act & Assert
        (await SendAsync(host, "1", "stamp-1")).Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(host, "1", "stamp-1", claimType: "sst")).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheClientAborted_ShouldRethrowTheCancellation()
    {
        // Arrange
        var isNextCalled = false;
        var middleware = new MilvaSecurityStampValidationMiddleware(_ => { isNextCalled = true; return Task.CompletedTask; },
                                                                    Options.Create(new SecurityStampOptions()),
                                                                    NullLogger<MilvaSecurityStampValidationMiddleware>.Instance);
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(canceled: true) };
        var user = new Mock<ICurrentUser>();
        user.Setup(u => u.IsAuthenticated).Returns(true);
        user.Setup(u => u.UserId).Returns("1");
        user.Setup(u => u.FindClaimValue("security_stamp")).Returns("stamp-1");
        var store = new Mock<ISecurityStampStore>();
        store.Setup(s => s.GetAsync("1", It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

        // Act
        var act = () => middleware.InvokeAsync(context, user.Object, store.Object);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        isNextCalled.Should().BeFalse();
    }

    [Fact]
    public void UseMilvaSecurityStampValidation_WithoutRegistration_ShouldThrow()
    {
        // Arrange
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());

        // Act
        var act = () => app.UseMilvaSecurityStampValidation();

        // Assert
        act.Should().Throw<MilvaDeveloperException>();
    }

    [Theory]
    [InlineData("", 30)]
    [InlineData("security_stamp", -1)]
    public void Options_WithInvalidValues_ShouldThrow(string claimType, int cacheSeconds)
    {
        // Arrange
        using var provider = new ServiceCollection().AddMilvaSecurityStampValidation<TestSecurityStampSource>(o =>
        {
            o.StampClaimType = claimType;
            o.CacheDuration = TimeSpan.FromSeconds(cacheSeconds);
        }).BuildServiceProvider();

        // Act
        var act = () => provider.GetRequiredService<IOptions<SecurityStampOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>();
    }

    private Task<MiddlewareTestHost> StartAsync(Action<SecurityStampOptions> configure = null)
        => MiddlewareTestHost.StartAsync(services => services.AddMilvaSecurityStampValidation<TestSecurityStampSource>(configure)
                                                             .AddSingleton<ISecurityStampSource>(_source),
                                         app =>
                                         {
                                             app.UseMilvaSecurityStampValidation();
                                             app.Run(context => context.Response.WriteAsync("passed"));
                                         });

    private static async Task<HttpStatusCode> SendAsync(MiddlewareTestHost host, string userId, string stamp, string path = "/", string claimType = "security_stamp")
    {
        using var request = CreateRequest(path, userId, stamp, claimType);
        using var response = await host.Client.SendAsync(request, CancellationToken);

        return response.StatusCode;
    }

    private static HttpRequestMessage CreateRequest(string path, string userId, string stamp, string claimType = "security_stamp")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (userId != null)
            request.Headers.TryAddWithoutValidation(MiddlewareTestHost.UserHeader, userId);

        if (stamp != null)
            request.Headers.TryAddWithoutValidation(MiddlewareTestHost.ClaimHeader, $"{claimType}={stamp}");

        return request;
    }
}
