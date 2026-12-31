using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Milvasoft.Core.Exceptions;
using Milvasoft.Identity.Builder;
using Milvasoft.Identity.Concrete.Entity;
using Milvasoft.Identity.Concrete.Options;
using System.Security.Cryptography;

namespace Milvasoft.UnitTests.IdentityTests;

[Trait("Identity Unit Tests", "Milvasoft.Identity project unit tests.")]
public class MilvaIdentityBuilderTests
{
    public class BuilderTestUser : MilvaUser<int>;

    private static string CreateKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    #region WithOptions

    [Fact]
    public void WithOptions_WithoutTokenValidationParameters_ShouldThrowDeveloperException()
    {
        // Arrange
        var builder = new ServiceCollection().AddMilvaIdentity<BuilderTestUser, int>(configurationManager: null);

        // Act
        Action act = () => builder.WithOptions(options => options.Token.SymmetricPublicKey = CreateKey());

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage("*TokenValidationParameters*");
    }

    [Fact]
    public void WithOptions_WithNullToken_ShouldThrowDeveloperException()
    {
        // Arrange
        var builder = new ServiceCollection().AddMilvaIdentity<BuilderTestUser, int>(configurationManager: null);

        // Act
        Action act = () => builder.WithOptions(options => options.Token = null);

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage("*Token*");
    }

    [Fact]
    public void WithOptions_WithTokenValidationParameters_ShouldSetIssuerSigningKey()
    {
        // Arrange
        var builder = new ServiceCollection().AddMilvaIdentity<BuilderTestUser, int>(configurationManager: null);

        // Act
        builder.WithOptions(options =>
        {
            options.Token.SymmetricPublicKey = CreateKey();
            options.Token.TokenValidationParameters = new TokenValidationParameters();
        });

        // Assert
        builder.IdentityOptions.Token.TokenValidationParameters.IssuerSigningKey.Should().NotBeNull();
    }

    [Fact]
    public void WithOptions_FromConfigurationWithoutSection_ShouldThrowDeveloperException()
    {
        // Arrange
        var builder = new ServiceCollection().AddMilvaIdentity<BuilderTestUser, int>(new ConfigurationManager());

        // Act
        Action act = () => builder.WithOptions();

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage($"*{MilvaIdentityOptions.SectionName}*");
    }

    [Fact]
    public void WithOptions_FromConfigurationWithoutTokenValidationParameters_ShouldThrowDeveloperException()
    {
        // Arrange
        var configuration = new ConfigurationManager();
        configuration[$"{MilvaIdentityOptions.SectionName}:Token:SymmetricPublicKey"] = CreateKey();
        var builder = new ServiceCollection().AddMilvaIdentity<BuilderTestUser, int>(configuration);

        // Act
        Action act = () => builder.WithOptions();

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage("*TokenValidationParameters*");
    }

    [Fact]
    public void WithOptions_FromConfigurationWithValidSection_ShouldConfigureCorrectly()
    {
        // Arrange
        var configuration = new ConfigurationManager();
        configuration[$"{MilvaIdentityOptions.SectionName}:Token:SymmetricPublicKey"] = CreateKey();
        configuration[$"{MilvaIdentityOptions.SectionName}:Token:TokenValidationParameters:ValidIssuer"] = "issuer";
        var builder = new ServiceCollection().AddMilvaIdentity<BuilderTestUser, int>(configuration);

        // Act
        builder.WithOptions();

        // Assert
        builder.IdentityOptions.Token.TokenValidationParameters.ValidIssuer.Should().Be("issuer");
        builder.IdentityOptions.Token.TokenValidationParameters.IssuerSigningKey.Should().NotBeNull();
    }

    #endregion
}
