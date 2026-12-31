using FluentAssertions;
using Microsoft.Extensions.Logging;
using Milvasoft.Middlewares.Redis.RateLimiting;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using Milvasoft.UnitTests.TestHelpers;
using Moq;
using StackExchange.Redis;
using System.Threading.RateLimiting;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares.Redis rate limiter unit tests.")]
public class RedisFixedWindowRateLimiterTests
{
    private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

    private readonly ManualTimeProvider _time = new();
    private readonly FakeRateLimitRedis _redis = new();
    private readonly Mock<ILogger> _logger = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AcquireAsync_WithConcurrentCallsOfTwoServers_ShouldAcquireTheLimitOnce()
    {
        // Arrange
        await using var first = CreateLimiter(limit: 10);
        await using var second = CreateLimiter(limit: 10);

        // Act
        var leases = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(async () => await (i % 2 == 0 ? first : second).AcquireAsync(1, CancellationToken), CancellationToken)));

        // Assert
        leases.Count(l => l.IsAcquired).Should().Be(10);
    }

    [Fact]
    public async Task AcquireAsync_OverTheLimit_ShouldReturnTheRemainingTimeOfRedis()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1);

        // Act
        using var acquired = await limiter.AcquireAsync(1, CancellationToken);
        using var rejected = await limiter.AcquireAsync(1, CancellationToken);

        // Assert
        acquired.IsAcquired.Should().BeTrue();
        acquired.TryGetMetadata(MetadataName.RetryAfter, out _).Should().BeFalse();
        rejected.IsAcquired.Should().BeFalse();
        rejected.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter).Should().BeTrue();
        retryAfter.Should().Be(TimeSpan.FromMilliseconds(1500));
    }

    [Fact]
    public async Task AcquireAsync_ShouldSendLimitWindowAndPermitsForThePrefixedKey()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 5);
        string sentKey = null;
        RedisValue[] sentValues = null;
        _redis.Command = (key, values) =>
        {
            (sentKey, sentValues) = (key, values);
            return Task.FromResult(RedisResult.Create([(RedisValue)1, 0]));
        };

        // Act
        await limiter.AcquireAsync(3, CancellationToken);

        // Assert
        sentKey.Should().Be("app:key");
        sentValues.Should().Equal(5, 60_000, 3);
    }

    [Fact]
    public async Task AttemptAcquire_ShouldNotDecideAndNotCount()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1);

        // Act
        using var lease = limiter.AttemptAcquire();

        // Assert
        lease.IsAcquired.Should().BeFalse();
        lease.MetadataNames.Should().BeEmpty();
        _redis.Counts.Should().BeEmpty();
        limiter.GetStatistics().Should().BeNull();
    }

    [Fact]
    public async Task Acquire_WithMorePermitsThanTheLimit_ShouldThrow()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 2);

        // Act & Assert
        limiter.Invoking(l => l.AttemptAcquire(3)).Should().Throw<ArgumentOutOfRangeException>();
        await limiter.Invoking(l => l.AcquireAsync(3, CancellationToken).AsTask()).Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseLocalLimit_WhenRedisFails_ShouldCountInMemoryUntilTheWindowEnds(bool isConnected)
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 2);
        _redis.IsConnected = isConnected;
        _redis.Command = (_, _) => Task.FromException<RedisResult>(new TimeoutException());

        // Act
        var first = await AcquireManyAsync(limiter, 5);
        _time.Advance(TimeSpan.FromSeconds(20));
        using var rejected = await limiter.AcquireAsync(1, CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(40));
        var second = await AcquireManyAsync(limiter, 5);

        // Assert
        first.Should().Be(2);
        rejected.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter).Should().BeTrue();
        retryAfter.Should().Be(TimeSpan.FromSeconds(40));
        second.Should().Be(2);
    }

    [Fact]
    public async Task UseLocalLimit_WithConcurrentCalls_ShouldNotExceedTheLimit()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 10);
        _redis.IsConnected = false;

        // Act
        var leases = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(async () => await limiter.AcquireAsync(1, CancellationToken), CancellationToken)));

        // Assert
        leases.Count(l => l.IsAcquired).Should().Be(10);
    }

    [Theory]
    [InlineData(RateLimitFailureBehavior.Allow, 5)]
    [InlineData(RateLimitFailureBehavior.Reject, 0)]
    public async Task FailureBehavior_WhenRedisIsDisconnected_ShouldBeApplied(RateLimitFailureBehavior behavior, int expected)
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 2, behavior);
        _redis.IsConnected = false;

        // Act
        var acquired = await AcquireManyAsync(limiter, 5);

        // Assert
        acquired.Should().Be(expected);
    }

    [Fact]
    public async Task Failure_ShouldBeLoggedOncePerOutage()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 100);

        // Act
        _redis.IsConnected = false;
        await AcquireManyAsync(limiter, 3);
        _redis.IsConnected = true;
        await AcquireManyAsync(limiter, 3);
        _redis.IsConnected = false;
        await AcquireManyAsync(limiter, 3);

        // Assert
        _logger.Invocations.Count(i => i.Method.Name == nameof(ILogger.Log)).Should().Be(2);
    }

    [Fact]
    public async Task AcquireAsync_WhenCanceledWhileRedisAnswers_ShouldThrowInsteadOfUsingTheFailureBehavior()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 1, RateLimitFailureBehavior.Allow);
        using var source = new CancellationTokenSource();
        _redis.Command = (_, _) => new TaskCompletionSource<RedisResult>().Task;

        // Act
        var acquiring = limiter.AcquireAsync(1, source.Token).AsTask();
        var idleDuration = limiter.IdleDuration;
        await source.CancelAsync();

        // Assert
        idleDuration.Should().BeNull();
        await acquiring.Invoking(t => t).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task IdleDuration_ShouldGrowSinceTheLastUseButNotWhileTheLocalWindowIsOpen()
    {
        // Arrange
        await using var limiter = CreateLimiter(limit: 2);
        await limiter.AcquireAsync(1, CancellationToken);

        // Act
        _time.Advance(TimeSpan.FromSeconds(15));
        var afterRedis = limiter.IdleDuration;
        _redis.IsConnected = false;
        await limiter.AcquireAsync(1, CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(59));
        var inLocalWindow = limiter.IdleDuration;
        _time.Advance(TimeSpan.FromSeconds(1));
        var afterLocalWindow = limiter.IdleDuration;

        // Assert
        afterRedis.Should().Be(TimeSpan.FromSeconds(15));
        inLocalWindow.Should().BeNull();
        afterLocalWindow.Should().Be(TimeSpan.FromSeconds(60));
    }

    [Theory]
    [InlineData(0, 1000, RateLimitFailureBehavior.Allow)]
    [InlineData(-1, 1000, RateLimitFailureBehavior.Allow)]
    [InlineData(1, 0, RateLimitFailureBehavior.Allow)]
    [InlineData(1, -1, RateLimitFailureBehavior.Allow)]
    [InlineData(1, 1000, (RateLimitFailureBehavior)9)]
    public void Constructor_WithInvalidOptions_ShouldThrow(int limit, int windowMilliseconds, RateLimitFailureBehavior behavior)
    {
        // Arrange
        var options = new RedisFixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMilliseconds(windowMilliseconds), FailureBehavior = behavior };

        // Act
        var act = () => new RedisFixedWindowRateLimiter(_redis.Accessor, "key", options);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static async Task<int> AcquireManyAsync(RateLimiter limiter, int count)
    {
        var acquired = 0;

        for (var i = 0; i < count; i++)
        {
            using var lease = await limiter.AcquireAsync(1, CancellationToken);

            if (lease.IsAcquired)
                acquired++;
        }

        return acquired;
    }

    private RedisFixedWindowRateLimiter CreateLimiter(int limit, RateLimitFailureBehavior behavior = RateLimitFailureBehavior.UseLocalLimit)
        => new(_redis.Accessor, "key", new RedisFixedWindowRateLimiterOptions { PermitLimit = limit, Window = _window, FailureBehavior = behavior }, _logger.Object, _time);
}
