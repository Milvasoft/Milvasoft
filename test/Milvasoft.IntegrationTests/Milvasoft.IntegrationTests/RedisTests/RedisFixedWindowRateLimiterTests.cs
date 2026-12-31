using FluentAssertions;
using Milvasoft.Middlewares.Redis.RateLimiting;
using StackExchange.Redis;
using System.Threading.RateLimiting;

namespace Milvasoft.IntegrationTests.RedisTests;

[Collection(nameof(RedisTestCollection))]
[Trait("Redis Integration Tests", "Integration tests for the Redis rate limiter.")]
public class RedisFixedWindowRateLimiterTests(RedisFixture redis)
{
    private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

    private readonly RedisFixture _redis = redis;
    private readonly string _prefix = RedisFixture.CreatePrefix();

    private string RedisKey => $"{_prefix}key";
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AcquireAsync_WithConcurrentCallsOfTwoServers_ShouldAcquireExactlyTheLimit()
    {
        // Arrange
        await using var firstServer = CreateLimiter(limit: 25, _window);
        await using var secondServer = CreateLimiter(limit: 25, _window, isSecondServer: true);

        // Act
        var leases = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => (i % 2 == 0 ? firstServer : secondServer).AcquireAsync(1, CancellationToken).AsTask()));

        // Assert
        leases.Count(l => l.IsAcquired).Should().Be(25);
        ((int)await _redis.Database.HashGetAsync(RedisKey, "count")).Should().Be(25);
        (await _redis.Database.KeyTimeToLiveAsync(RedisKey)).Should().BePositive().And.BeLessThanOrEqualTo(_window);
    }

    [Fact]
    public async Task AcquireAsync_OverTheLimit_ShouldReturnTheRemainingTimeAndNotExtendTheWindow()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1, _window);
        using var acquired = await limiter.AcquireAsync(1, CancellationToken);
        var windowEnd = await _redis.Database.HashGetAsync(RedisKey, "end");

        // Act
        using var rejected = await limiter.AcquireAsync(1, CancellationToken);

        // Assert
        acquired.IsAcquired.Should().BeTrue();
        rejected.IsAcquired.Should().BeFalse();
        rejected.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter).Should().BeTrue();
        retryAfter.Should().BePositive().And.BeLessThanOrEqualTo(_window);
        (await _redis.Database.HashGetAsync(RedisKey, "end")).Should().Be(windowEnd);
        ((int)await _redis.Database.HashGetAsync(RedisKey, "count")).Should().Be(1);
    }

    [Fact]
    public async Task AcquireAsync_AfterTheWindow_ShouldStartANewOne()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1, TimeSpan.FromMilliseconds(200));
        using var first = await limiter.AcquireAsync(1, CancellationToken);

        // Act
        await _redis.WaitForExpirationAsync(RedisKey);
        using var second = await limiter.AcquireAsync(1, CancellationToken);

        // Assert
        first.IsAcquired.Should().BeTrue();
        second.IsAcquired.Should().BeTrue();
    }

    [Fact]
    public async Task AcquireAsync_WithSeveralPermits_ShouldAcquireAllOrNone()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 5, _window);

        // Act
        using var none = await limiter.AcquireAsync(0, CancellationToken);
        var existsAfterNone = await _redis.Database.KeyExistsAsync(RedisKey);
        using var three = await limiter.AcquireAsync(3, CancellationToken);
        using var tooMany = await limiter.AcquireAsync(3, CancellationToken);
        using var two = await limiter.AcquireAsync(2, CancellationToken);
        using var noneLeft = await limiter.AcquireAsync(0, CancellationToken);

        // Assert
        none.IsAcquired.Should().BeTrue();
        existsAfterNone.Should().BeFalse();
        three.IsAcquired.Should().BeTrue();
        tooMany.IsAcquired.Should().BeFalse();
        two.IsAcquired.Should().BeTrue();
        noneLeft.IsAcquired.Should().BeFalse();
    }

    [Fact]
    public async Task AcquireAsync_WithACounterWithoutEnd_ShouldStartAWindowThatExpires()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1, _window);
        await _redis.Database.HashSetAsync(RedisKey, "count", 100);

        // Act
        using var lease = await limiter.AcquireAsync(1, CancellationToken);

        // Assert
        lease.IsAcquired.Should().BeTrue();
        (await _redis.Database.KeyTimeToLiveAsync(RedisKey)).Should().BePositive().And.BeLessThanOrEqualTo(_window);
    }

    [Fact]
    public async Task AcquireAsync_AfterTheWindowWasConfiguredShorter_ShouldNotKeepTheLongWindow()
    {
        // Arrange
        await using var longWindow = CreateLimiter(limit: 1, TimeSpan.FromDays(1));
        await using var shortWindow = CreateLimiter(limit: 1, _window);
        await longWindow.AcquireAsync(1, CancellationToken);

        // Act
        using var lease = await shortWindow.AcquireAsync(1, CancellationToken);

        // Assert
        lease.IsAcquired.Should().BeTrue();
        (await _redis.Database.KeyTimeToLiveAsync(RedisKey)).Should().BePositive().And.BeLessThanOrEqualTo(_window);
    }

    [Fact]
    public async Task AcquireAsync_WithAKeyOfAnotherType_ShouldUseTheLocalLimit()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1, _window);
        await _redis.Database.StringSetAsync(RedisKey, "text", TimeSpan.FromMinutes(1));

        // Act
        using var first = await limiter.AcquireAsync(1, CancellationToken);
        using var second = await limiter.AcquireAsync(1, CancellationToken);

        // Assert
        first.IsAcquired.Should().BeTrue();
        second.IsAcquired.Should().BeFalse();
    }

    [Fact]
    public async Task AcquireAsync_WithAlignWindowToClock_ShouldEndTheWindowAtAMultipleOfItsLength()
    {
        // Arrange: a day, so that no window ends during the test run except at midnight.
        var window = TimeSpan.FromDays(1);
        await using var limiter = CreateLimiter(limit: 1, window, alignWindowToClock: true);
        var before = DateTimeOffset.UtcNow;

        // Act
        using var first = await limiter.AcquireAsync(1, CancellationToken);
        using var second = await limiter.AcquireAsync(1, CancellationToken);

        // Assert
        var windowEnd = (long)await _redis.Database.HashGetAsync(RedisKey, "end");
        first.IsAcquired.Should().BeTrue();
        second.IsAcquired.Should().BeFalse();
        (windowEnd % (long)window.TotalMilliseconds).Should().Be(0);
        DateTimeOffset.FromUnixTimeMilliseconds(windowEnd).Should().BeAfter(before.AddMinutes(-1)).And.BeOnOrBefore(before.Add(window).AddMinutes(1));
        second.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter).Should().BeTrue();
        retryAfter.Should().BePositive().And.BeLessThanOrEqualTo(window);
    }

    private RedisFixedWindowRateLimiter CreateLimiter(int limit, TimeSpan window, bool isSecondServer = false, bool alignWindowToClock = false)
        => new(_redis.CreateAccessor(_prefix, isSecondServer), "key", new RedisFixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, AlignWindowToClock = alignWindowToClock });
}
