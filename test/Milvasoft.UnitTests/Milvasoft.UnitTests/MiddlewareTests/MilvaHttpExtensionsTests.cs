using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Milvasoft.Core.Exceptions;
using Milvasoft.Middlewares.ExceptionHandling;
using Milvasoft.Middlewares.Http;
using Moq;
using System.Net;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares http extensions unit tests.")]
public class MilvaHttpExtensionsTests
{
    public static TheoryData<int, string, string> ThrowCases => new()
    {
        { 401, null, "Unauthorized" },
        { 401, "LoginRequired", "LoginRequired" },
        { 403, null, "Forbidden" },
        { 403, "NoAccess", "NoAccess" },
        { 419, null, "SessionTimeout" },
        { 419, "SessionEnded", "SessionEnded" },
    };

    [Theory]
    [MemberData(nameof(ThrowCases))]
    public async Task ThrowWith_ShouldBeReturnedByTheExceptionHandlingMiddleware(int statusCode, string messageKey, string expectedKey)
    {
        // Arrange
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();

        var middleware = new MilvaExceptionHandlingMiddleware(c =>
        {
            Throw(c.Response, statusCode, messageKey);
            return Task.CompletedTask;
        }, Options.Create(new ExceptionHandlingOptions()), NullLogger<MilvaExceptionHandlingMiddleware>.Instance);

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        context.Response.StatusCode.Should().Be(statusCode);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        var envelope = document.RootElement;
        envelope.GetProperty("messages")[0].GetProperty("key").GetString().Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(419)]
    public void ThrowWith_ShouldSetTheStatusCodeAndNotWrite(int statusCode)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        // Act
        Action act = () => Throw(context.Response, statusCode, null);

        // Assert
        act.Should().Throw<MilvaUserFriendlyException>();
        context.Response.StatusCode.Should().Be(statusCode);
        context.Response.Body.Length.Should().Be(0);
    }

    [Fact]
    public void ThrowWith_WhenTheResponseHasStarted_ShouldStillThrowTheUserFriendlyException()
    {
        // Arrange
        var response = new Mock<HttpResponse>();
        response.SetupGet(r => r.HasStarted).Returns(true);

        // Act
        Action act = () => response.Object.ThrowWithForbidden();

        // Assert
        act.Should().Throw<MilvaUserFriendlyException>();
        response.VerifySet(r => r.StatusCode = It.IsAny<int>(), Times.Never);
    }

    [Theory]
    [InlineData("Bearer abc.def.ghi", "abc.def.ghi")]
    [InlineData("bearer   abc  ", "abc")]
    [InlineData("Basic dXNlcjpwYXNz", null)]
    [InlineData("abc.def.ghi", null)]
    [InlineData("Bearerabc", null)]
    [InlineData("Bearer", null)]
    [InlineData("Bearer ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void GetTokenFromHeader_ShouldReturnOnlyTheTokenOfTheScheme(string header, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();

        if (header != null)
            context.Request.Headers.Authorization = header;

        var accessor = new HttpContextAccessor { HttpContext = context };

        // Act & Assert
        context.GetTokenFromHeader().Should().Be(expected);
        accessor.GetTokenFromHeader().Should().Be(expected);
    }

    [Fact]
    public void GetTokenFromHeader_WithAnotherScheme_ShouldReturnItsToken()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "ApiKey abc";

        // Act & Assert
        context.GetTokenFromHeader("ApiKey").Should().Be("abc");
    }

    [Fact]
    public void GetTokenFromHeader_WithoutRequest_ShouldReturnNull()
        => new HttpContextAccessor().GetTokenFromHeader().Should().BeNull();

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("::1", "::1")]
    [InlineData(null, null)]
    public void GetClientIpAddress_ShouldReturnTheAddressOfTheConnection(string remote, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = remote == null ? null : IPAddress.Parse(remote);
        context.Connection.LocalIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.1";
        context.Request.Headers["X-Real-IP"] = "198.51.100.2";

        // Act & Assert
        context.GetClientIpAddress().Should().Be(expected);
    }

    [Theory]
    [InlineData("abc.def.ghi", true, "abc.def.ghi")]
    [InlineData("abc.def.ghi", false, null)]
    [InlineData("Bearer abc", true, "abc")]
    [InlineData("Bearer abc", false, "abc")]
    [InlineData("Basic dXNlcjpwYXNz", true, null)]
    [InlineData("Bearer", true, null)]
    [InlineData("", true, null)]
    [InlineData(null, true, null)]
    public void GetTokenFromHeader_WithAllowMissingScheme_ShouldAcceptOnlyABareToken(string header, bool allowMissingScheme, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();

        if (header != null)
            context.Request.Headers.Authorization = header;

        var accessor = new HttpContextAccessor { HttpContext = context };

        // Act & Assert
        context.GetTokenFromHeader(allowMissingScheme).Should().Be(expected);
        accessor.GetTokenFromHeader(allowMissingScheme).Should().Be(expected);
    }

    [Theory]
    [InlineData("203.0.113.7", true, "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", true, "203.0.113.7")]
    [InlineData("::1", true, "0.0.0.1")]
    [InlineData("::1", false, "::1")]
    [InlineData(null, true, null)]
    public void GetClientIpAddress_WithAlwaysMapToIPv4_ShouldReturnTheIPv4Form(string remote, bool alwaysMapToIPv4, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = remote == null ? null : IPAddress.Parse(remote);

        // Act & Assert
        context.GetClientIpAddress(alwaysMapToIPv4).Should().Be(expected);
    }

    private static void Throw(HttpResponse response, int statusCode, string messageKey)
    {
        switch (statusCode)
        {
            case 401:
                response.ThrowWithUnauthorized(messageKey);
                break;
            case 403:
                response.ThrowWithForbidden(messageKey);
                break;
            default:
                response.ThrowWithSessionTimeout(messageKey);
                break;
        }
    }
}
