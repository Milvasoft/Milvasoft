using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Milvasoft.Core.Exceptions;
using Milvasoft.Identity.Accessor;
using Milvasoft.Identity.Builder;
using Moq;
using System.Net;
using System.Security.Claims;

namespace Milvasoft.UnitTests.IdentityTests;

[Trait("Identity Unit Tests", "Milvasoft.Identity current user unit tests.")]
public class HttpContextCurrentUserTests
{
    private static HttpContextCurrentUser Create(HttpContext context, CurrentUserOptions options = null)
        => new(new HttpContextAccessor { HttpContext = context }, Options.Create(options ?? new CurrentUserOptions()));

    private static DefaultHttpContext CreateContext(string authenticationType, params Claim[] claims)
        => new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType)) };

    [Fact]
    public void Members_WithAuthenticatedUser_ShouldReadTheClaims()
    {
        // Arrange
        var context = CreateContext("Bearer",
                                    new Claim(ClaimTypes.NameIdentifier, "42"),
                                    new Claim(ClaimTypes.Name, "john"),
                                    new Claim(ClaimTypes.Role, "admin"),
                                    new Claim(ClaimTypes.Role, "editor"),
                                    new Claim("session", "s1"));
        context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.7");
        var user = Create(context);

        // Act & Assert
        user.IsAuthenticated.Should().BeTrue();
        user.UserId.Should().Be("42");
        user.UserName.Should().Be("john");
        user.Roles.Should().Equal("admin", "editor");
        user.IpAddress.Should().Be("203.0.113.7");
        user.FindClaimValue("session").Should().Be("s1");
        user.TryGetUserId<int>(out var id).Should().BeTrue();
        id.Should().Be(42);
        user.GetRequiredUserId<long>().Should().Be(42);
        user.GetRequiredUserId<string>().Should().Be("42");
    }

    [Fact]
    public void Members_WithOwnClaimTypes_ShouldReadThem()
    {
        // Arrange
        var id = Guid.NewGuid();
        var context = CreateContext("Bearer", new Claim("sub", id.ToString()), new Claim("preferred_username", "john"), new Claim("roles", "admin"));
        var user = Create(context, new CurrentUserOptions { UserIdClaimType = "sub", UserNameClaimType = "preferred_username", RoleClaimType = "roles" });

        // Act & Assert
        user.GetRequiredUserId<Guid>().Should().Be(id);
        user.UserName.Should().Be("john");
        user.Roles.Should().Equal("admin");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Members_WithoutAuthenticatedUser_ShouldBeEmpty(bool hasRequest)
    {
        // Arrange
        // Claims of an identity without an authentication type must not be trusted.
        var context = hasRequest
            ? CreateContext(null, new Claim(ClaimTypes.NameIdentifier, "42"), new Claim(ClaimTypes.Name, "john"), new Claim(ClaimTypes.Role, "admin"))
            : null;
        var user = Create(context);

        // Act & Assert
        user.IsAuthenticated.Should().BeFalse();
        user.UserId.Should().BeNull();
        user.UserName.Should().BeNull();
        user.Roles.Should().BeEmpty();
        user.IpAddress.Should().BeNull();
        user.FindClaimValue(ClaimTypes.Role).Should().BeNull();
        user.TryGetUserId<int>(out var id).Should().BeFalse();
        id.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-number")]
    public void GetRequiredUserId_WithoutValidId_ShouldThrowNotLoggedIn(string value)
    {
        // Arrange
        var user = Create(CreateContext("Bearer", value == null ? [] : [new Claim(ClaimTypes.NameIdentifier, value)]));

        // Act
        Action act = () => user.GetRequiredUserId<int>();

        // Assert
        var exception = act.Should().Throw<MilvaUserFriendlyException>().WithMessage("Unauthorized").Which;
        exception.ExceptionCode.Should().Be((int)MilvaException.NotLoggedInUser);
    }

    [Fact]
    public void AddMilvaCurrentUser_ShouldRegisterScopedServiceWithOptions()
    {
        // Arrange
        using var provider = new ServiceCollection().AddMilvaCurrentUser(o => o.UserIdClaimType = "sub").BuildServiceProvider(validateScopes: true);
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = CreateContext("Bearer", new Claim("sub", "7"));
        using var scope = provider.CreateScope();

        // Act
        var user = scope.ServiceProvider.GetRequiredService<ICurrentUser>();

        // Assert
        user.UserId.Should().Be("7");
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
    }

    [Fact]
    public void AddMilvaCurrentUser_ShouldKeepAnEarlierRegistration()
    {
        // Arrange
        var own = Mock.Of<ICurrentUser>();
        using var provider = new ServiceCollection().AddSingleton(own).AddMilvaCurrentUser().BuildServiceProvider();

        // Act & Assert
        provider.GetRequiredService<ICurrentUser>().Should().BeSameAs(own);
    }
}
