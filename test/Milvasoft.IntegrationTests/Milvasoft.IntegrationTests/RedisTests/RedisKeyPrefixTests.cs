using FluentAssertions;
using StackExchange.Redis;

namespace Milvasoft.IntegrationTests.RedisTests;

[Collection(nameof(RedisTestCollection))]
[Trait("Redis Integration Tests", "Integration tests for the key prefix of the Redis accessor.")]
public class RedisKeyPrefixTests(RedisFixture redis)
{
    private readonly RedisFixture _redis = redis;
    private readonly string _prefix = RedisFixture.CreatePrefix();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accessor_ShouldWriteReadAndDeleteThePrefixedKey()
    {
        // Arrange
        var accessor = _redis.CreateAccessor(_prefix);
        var unprefixedKey = $"{Guid.NewGuid():N}";
        await _redis.Database.StringSetAsync(unprefixedKey, "\"other\"", TimeSpan.FromMinutes(1));

        // Act
        await accessor.SetAsync(unprefixedKey, "value", TimeSpan.FromMinutes(1));
        var stored = await _redis.Database.StringGetAsync(_prefix + unprefixedKey);
        var read = await accessor.GetAsync<string>(unprefixedKey);
        var isRemoved = await accessor.RemoveAsync(unprefixedKey);

        // Assert
        ((string)stored).Should().Be("\"value\"");
        read.Should().Be("value");
        isRemoved.Should().BeTrue();
        (await _redis.Database.KeyExistsAsync(_prefix + unprefixedKey)).Should().BeFalse();
        ((string)await _redis.Database.StringGetAsync(unprefixedKey)).Should().Be("\"other\"");
    }

    [Fact]
    public async Task Accessors_WithOtherPrefixes_ShouldNotSeeTheKeysOfEachOther()
    {
        // Arrange
        var first = _redis.CreateAccessor($"{_prefix}first:");
        var second = _redis.CreateAccessor($"{_prefix}second:");

        // Act
        await first.SetAsync("key", "value", TimeSpan.FromMinutes(1));

        // Assert
        (await first.KeyExistsAsync("key")).Should().BeTrue();
        (await second.KeyExistsAsync("key")).Should().BeFalse();
        (await second.RemoveAsync("key")).Should().BeFalse();
        (await first.KeyExistsAsync("key")).Should().BeTrue();
    }

    [Fact]
    public async Task RemoveAsync_WithSeveralKeys_ShouldDeleteOnlyThePrefixedKeys()
    {
        // Arrange
        var first = _redis.CreateAccessor($"{_prefix}first:");
        var second = _redis.CreateAccessor($"{_prefix}second:");

        foreach (var key in new[] { "a", "b" })
        {
            await first.SetAsync(key, "value", TimeSpan.FromMinutes(1));
            await second.SetAsync(key, "value", TimeSpan.FromMinutes(1));
        }

        // Act
        var removed = await first.RemoveAsync(["a", "b", "missing"]);

        // Assert
        removed.Should().Be(2);
        (await second.KeyExistsAsync("a")).Should().BeTrue();
        (await second.KeyExistsAsync("b")).Should().BeTrue();
    }

    [Theory]
    // The other prefix would match when the special characters were used as a pattern.
    [InlineData("app:", "app2:")]
    [InlineData("a*b:", "a-x-b:")]
    [InlineData("a?b:", "axb:")]
    [InlineData("[ab]:", "a:")]
    [InlineData("a[^x]:", "ab:")]
    [InlineData("a\\*:", "a*:")]
    [InlineData("*", "x")]
    public async Task Purge_ShouldDeleteOnlyTheKeysOfThePrefix(string prefix, string otherPrefix)
    {
        foreach (var isAsync in new[] { true, false })
        {
            // Arrange
            var accessor = _redis.CreateAccessor(_prefix + prefix);
            await accessor.SetAsync("first", "value", TimeSpan.FromMinutes(1));
            await accessor.SetAsync("second", "value", TimeSpan.FromMinutes(1));
            await _redis.Database.StringSetAsync($"{_prefix}{otherPrefix}first", "other", TimeSpan.FromMinutes(1));

            // Act
            if (isAsync)
                await accessor.PurgeAsync();
            else
                accessor.Purge();

            // Assert
            (await _redis.Database.KeyExistsAsync($"{_prefix}{prefix}first")).Should().BeFalse();
            (await _redis.Database.KeyExistsAsync($"{_prefix}{prefix}second")).Should().BeFalse();
            (await _redis.Database.KeyExistsAsync($"{_prefix}{otherPrefix}first")).Should().BeTrue();
        }
    }

    [Fact]
    public async Task PurgeAsync_WithManyKeys_ShouldDeleteAllOfThem()
    {
        // Arrange
        var accessor = _redis.CreateAccessor(_prefix);
        var keys = Enumerable.Range(0, 5_000).Select(i => (RedisKey)$"{_prefix}{i}").ToArray();
        await Task.WhenAll(keys.Select(k => _redis.Database.StringSetAsync(k, "value", TimeSpan.FromMinutes(5)))).WaitAsync(CancellationToken);

        // Act
        await accessor.PurgeAsync();

        // Assert
        (await _redis.Database.KeyExistsAsync(keys)).Should().Be(0);
    }
}
