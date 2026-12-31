using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Caching.Builder;
using Milvasoft.Caching.InMemory;
using Milvasoft.Caching.InMemory.Accessor;
using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Accessor;

namespace Milvasoft.UnitTests.CachingTests;

[Trait("Caching Unit Tests", "Unit tests for Milvasoft.Caching projects.")]
public class CachingServiceCollectionExtensionTests
{
    [Fact]
    public void WithInMemoryAccessor_FromConfigurationWithoutSection_ShouldRegisterDefaults()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddMilvaCaching(new ConfigurationManager()).WithInMemoryAccessor();

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IMemoryCacheAccessor>().IsConnected().Should().BeTrue();
    }

    [Fact]
    public void WithRedisAccessor_FromConfigurationWithoutSection_ShouldNotRegisterAccessor()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddMilvaCaching(new ConfigurationManager()).WithRedisAccessor();

        // Assert
        services.Should().NotContain(s => s.ServiceType == typeof(IRedisAccessor));
    }
}
