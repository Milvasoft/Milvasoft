using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Core.Exceptions;
using Milvasoft.Localization.Builder;
using Milvasoft.Localization.Redis;

namespace Milvasoft.UnitTests.LocalizationTests;

[Trait("Localization Unit Tests", "Unit tests for Milvasoft.Localization projects.")]
public class RedisLocalizationExtensionsTests
{
    [Fact]
    public void WithRedisManager_FromConfigurationWithoutSection_ShouldThrowDeveloperException()
    {
        // Arrange
        var services = new ServiceCollection();
        var builder = services.AddMilvaLocalization(new ConfigurationManager());
        var registrationCount = services.Count;

        // Act
        Action act = () => builder.WithRedisManager();

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage($"*{RedisLocalizationOptions.SectionName}*");
        services.Should().HaveCount(registrationCount);
    }
}
