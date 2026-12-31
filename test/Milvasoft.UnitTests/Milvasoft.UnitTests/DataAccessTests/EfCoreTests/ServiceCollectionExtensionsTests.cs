using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Core.Exceptions;
using Milvasoft.DataAccess.EfCore;
using Milvasoft.DataAccess.EfCore.Configuration;

namespace Milvasoft.UnitTests.DataAccessTests.EfCoreTests;

[Trait("EF Core Data Access Unit Tests", "Unit tests for Milvasoft.DataAccess.EfCore unit testable parts.")]
public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void ConfigureMilvaDataAccess_WithNullAction_ShouldAddDefault()
    {
        // Arrange
        var services = new ServiceCollection();
        services.ConfigureMilvaDataAccess(dataAccessConfiguration: null);
        var serviceProvider = services.BuildServiceProvider();

        // Act
        var configuration = serviceProvider.GetService<IDataAccessConfiguration>();

        // Assert
        configuration.Auditing.AuditDeletionDate.Should().BeTrue();
        configuration.DbContext.GetCurrentUserNameMethod.Should().BeNull();
    }

    [Fact]
    public void ConfigureMilvaDataAccess_WithAction_ShouldAddCorrectly()
    {
        // Arrange
        var services = new ServiceCollection();
        services.ConfigureMilvaDataAccess(opt =>
        {
            opt.DbContext.GetCurrentUserNameMethod = (sp) => "test";
        });
        var serviceProvider = services.BuildServiceProvider();

        // Act
        var configuration = serviceProvider.GetService<IDataAccessConfiguration>();

        // Assert
        configuration.Auditing.AuditDeletionDate.Should().BeTrue();
        configuration.DbContext.InvokeGetCurrentUserMethod(serviceProvider).Should().Be("test");
    }

    [Fact]
    public void ConfigureMilvaDataAccess_FromConfigurationWithoutSection_ShouldThrowDeveloperException()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        Action act = () => services.ConfigureMilvaDataAccess(new ConfigurationManager());

        // Assert
        act.Should().Throw<MilvaDeveloperException>().WithMessage($"*{DataAccessConfiguration.SectionName}*");
    }

    [Fact]
    public void ConfigureMilvaDataAccess_FromConfigurationWithSection_ShouldAddCorrectly()
    {
        // Arrange
        var configurationManager = new ConfigurationManager();
        configurationManager[$"{DataAccessConfiguration.SectionName}:Auditing:AuditCreator"] = "true";
        var services = new ServiceCollection();

        // Act
        services.ConfigureMilvaDataAccess(configurationManager);

        // Assert
        using var serviceProvider = services.BuildServiceProvider();
        serviceProvider.GetService<IDataAccessConfiguration>().Auditing.AuditCreator.Should().BeTrue();
    }
}
