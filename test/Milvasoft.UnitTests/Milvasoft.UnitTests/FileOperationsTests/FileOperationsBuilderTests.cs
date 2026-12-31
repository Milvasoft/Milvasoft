using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Core.Exceptions;
using Milvasoft.FileOperations.Abstract;
using Milvasoft.FileOperations.Builder;

namespace Milvasoft.UnitTests.FileOperationsTests;

[Trait("FileOperations Unit Tests", "Unit tests for Milvasoft.FileOperations project.")]
public class FileOperationsBuilderTests
{
    [Fact]
    public void WithJsonOperations_FromConfigurationWithoutSection_ShouldThrowDeveloperException()
    {
        // Arrange
        var services = new ServiceCollection();
        var builder = services.AddFileOperations(new ConfigurationManager());

        // Act
        Action act = () => builder.WithJsonOperations();

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage($"*{JsonFileOperationsOptions.SectionName}*");
        services.Should().BeEmpty();
    }

    [Fact]
    public void WithJsonOperations_FromConfigurationWithSection_ShouldRegisterConfiguredOptions()
    {
        // Arrange
        var configuration = new ConfigurationManager();
        configuration[$"{JsonFileOperationsOptions.SectionName}:BasePath"] = "data";
        var services = new ServiceCollection();

        // Act
        services.AddFileOperations(configuration).WithJsonOperations();

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IJsonFileOperationOptions>().BasePath.Should().Be("data");
    }
}
