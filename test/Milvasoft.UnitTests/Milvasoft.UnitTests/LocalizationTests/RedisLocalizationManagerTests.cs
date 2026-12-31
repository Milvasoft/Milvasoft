using FluentAssertions;
using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Options;
using Milvasoft.Localization.Redis;
using Moq;
using StackExchange.Redis;
using System.Globalization;
using System.Net;

namespace Milvasoft.UnitTests.LocalizationTests;

[Trait("Localization Unit Tests", "Milvasoft.Localization.Redis project unit tests.")]
public class RedisLocalizationManagerTests
{
    [Theory]
    [InlineData("", "*")]
    [InlineData("app[1]:", @"app\[1\]:*")]
    public void GetAllStrings_WithKeyPrefix_ShouldScanAndReadTheKeysOfThePrefix(string prefix, string expectedPatternStart)
    {
        // Arrange
        var culture = CultureInfo.CurrentUICulture.Name;
        var server = new Mock<IServer>();
        var database = new Mock<IDatabase>();
        var multiplexer = new Mock<IConnectionMultiplexer>();
        var patterns = new List<string>();
        var readKeys = new List<string>();

        multiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);
        multiplexer.Setup(m => m.GetServer(It.IsAny<EndPoint>(), It.IsAny<object>())).Returns(server.Object);
        server.Setup(s => s.Keys(It.IsAny<int>(), It.IsAny<RedisValue>(), It.IsAny<int>(), It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CommandFlags>()))
              .Callback((int _, RedisValue pattern, int _, long _, int _, CommandFlags _) => patterns.Add(pattern))
              .Returns([$"{prefix}{culture}:Name"]);
        database.Setup(d => d.StringGet(It.IsAny<RedisKey[]>(), It.IsAny<CommandFlags>()))
                .Callback((RedisKey[] keys, CommandFlags _) => readKeys.AddRange(keys.Select(k => k.ToString())))
                .Returns(["Value"]);

        var cachingOptions = new RedisCachingOptions("localhost:6379") { KeyPrefix = prefix };
        var localizationOptions = new RedisLocalizationOptions { KeyFormatMethod = (key, cultureName) => $"{cultureName}:{key}" };
        var manager = new RedisLocalizationManager(new RedisAccessor(multiplexer.Object, cachingOptions), cachingOptions, localizationOptions);

        // Act
        var strings = manager.GetAllStrings(false).ToList();

        // Assert
        patterns.Should().Equal(expectedPatternStart == "*" ? $"{culture}:*" : expectedPatternStart[..^1] + $"{culture}:*");
        readKeys.Should().Equal($"{prefix}{culture}:Name");
        strings.Should().ContainSingle().Which.Key.Should().Be($"{culture}:Name");
    }
}
