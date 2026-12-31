using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Localization.Builder;
using Milvasoft.Localization.Resx;

namespace Milvasoft.UnitTests.LocalizationTests;

[Trait("Localization Unit Tests", "Unit tests for Milvasoft.Localization projects.")]
public class ResxLocalizationTests
{
    public class ResxTestResource;

    [Fact]
    public void WithResxManager_FromConfigurationWithoutSection_ShouldThrowDeveloperException()
    {
        // Arrange
        var builder = new ServiceCollection().AddMilvaLocalization(new ConfigurationManager());

        // Act
        Action act = () => builder.WithResxManager<ResxTestResource>();

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage($"*{ResxLocalizationOptions.SectionName}*");
    }

    [Fact]
    public void WithResxManager_FromConfigurationWithSection_ShouldRegisterOptions()
    {
        // Arrange
        var configuration = new ConfigurationManager();
        configuration[$"{ResxLocalizationOptions.SectionName}:KeyFormat"] = "App.{0}";
        var services = new ServiceCollection();

        // Act
        services.AddMilvaLocalization(configuration).WithResxManager<ResxTestResource>();

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ILocalizationOptions>().Should().BeOfType<ResxLocalizationOptions>().Which.KeyFormat.Should().Be("App.{0}");
    }
}
