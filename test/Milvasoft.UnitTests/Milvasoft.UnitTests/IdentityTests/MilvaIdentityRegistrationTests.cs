using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Milvasoft.Core;
using Milvasoft.Core.Utils;
using Milvasoft.Identity.Abstract;
using Milvasoft.Identity.Builder;
using Milvasoft.Identity.Concrete.Entity;
using System.Security.Cryptography;

namespace Milvasoft.UnitTests.IdentityTests;

[Trait("Identity Unit Tests", "Milvasoft.Identity project unit tests.")]
public class MilvaIdentityRegistrationTests
{
    public class RegistrationTestUser : MilvaUser<int>;

    [Fact]
    public void WithDefaultUserManager_WithoutAddMilvaLazy_ShouldResolveWorkingUserManager()
    {
        // Arrange
        var services = new ServiceCollection();
        ConfigureIdentity(services);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var user = new RegistrationTestUser { UserName = "john" };
        var password = CreateKey();

        // Act
        var userManager = scope.ServiceProvider.GetRequiredService<IMilvaUserManager<RegistrationTestUser, int>>();
        userManager.SetPasswordHash(user, password);

        // Assert
        userManager.CheckPassword(user, password, out _).Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddMilvaIdentity_WithAddMilvaLazyCalledToo_ShouldResolveUserManager(bool lazyFirst)
    {
        // Arrange
        var services = new ServiceCollection();

        if (lazyFirst)
            services.AddMilvaLazy();

        ConfigureIdentity(services);

        if (!lazyFirst)
            services.AddMilvaLazy();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var userManager = scope.ServiceProvider.GetRequiredService<IMilvaUserManager<RegistrationTestUser, int>>();
        var lazyHasher = scope.ServiceProvider.GetRequiredService<Lazy<IMilvaPasswordHasher>>();

        // Assert
        userManager.Should().NotBeNull();
        lazyHasher.Should().BeOfType<MilvaLazy<IMilvaPasswordHasher>>();
        lazyHasher.Value.Should().NotBeNull();
    }

    [Fact]
    public void AddMilvaIdentity_WithLazyAlreadyRegistered_ShouldNotRegisterAgain()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddMilvaLazy();

        // Act
        services.AddMilvaIdentity<RegistrationTestUser, int>(configurationManager: null);

        // Assert
        services.Count(s => s.ServiceType == typeof(Lazy<>)).Should().Be(1);
    }

    private static string CreateKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static void ConfigureIdentity(IServiceCollection services)
        => services.AddMilvaIdentity<RegistrationTestUser, int>(configurationManager: null)
                   .WithOptions(options =>
                   {
                       options.Token.SymmetricPublicKey = CreateKey();
                       options.Token.TokenValidationParameters = new TokenValidationParameters();
                   })
                   .WithDefaultUserManager();
}
