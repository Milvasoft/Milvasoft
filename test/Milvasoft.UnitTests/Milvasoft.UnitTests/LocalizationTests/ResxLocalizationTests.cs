using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Localization.Builder;
using Milvasoft.Localization.Resx;
using Moq;
using System.Globalization;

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResxLocalizationManager_WhenAnOperationWithCultureThrows_ShouldRestoreCultures(bool set)
    {
        // Arrange
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUICulture = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");

            var manager = new ResxLocalizationManager<ResxTestResource>(new Mock<IStringLocalizer<ResxTestResource>>().Object, new ResxLocalizationOptions());

            // Act. A null key is rejected after the culture was switched.
            Action act = set ? () => manager.Set(null, "value", "en-US") : () => manager.Remove(null, "en-US");

            // Assert
            act.Should().Throw<ArgumentNullException>();
            CultureInfo.CurrentCulture.Name.Should().Be("tr-TR");
            CultureInfo.CurrentUICulture.Name.Should().Be("tr-TR");
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUICulture;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResxLocalizationManager_WhenAnAsyncOperationWithCultureThrows_ShouldNotChangeCulturesOfTheCaller(bool set)
    {
        // Arrange
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        var manager = new ResxLocalizationManager<ResxTestResource>(new Mock<IStringLocalizer<ResxTestResource>>().Object, new ResxLocalizationOptions());

        // Act
        Func<Task> act = set ? () => manager.SetAsync(null, "value", "de-DE") : () => manager.RemoveAsync(null, "de-DE");

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
        CultureInfo.CurrentCulture.Should().Be(culture);
        CultureInfo.CurrentUICulture.Should().Be(uiCulture);
    }
}
