using FluentAssertions;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.Middlewares.Redis.Idempotency;

namespace Milvasoft.IntegrationTests.RedisTests;

[Collection(nameof(RedisTestCollection))]
[Trait("Redis Integration Tests", "Integration tests for the Redis idempotency store.")]
public class RedisIdempotencyStoreTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _retention = TimeSpan.FromHours(1);

    private static readonly IdempotentResponse _response = new()
    {
        StatusCode = 201,
        ContentType = "application/json",
        Body = [0, 1, 254, 255],
        Headers = new Dictionary<string, string> { ["Location"] = "/orders/1" }
    };

    private readonly RedisFixture _redis;
    private readonly string _prefix = RedisFixture.CreatePrefix();
    private readonly RedisIdempotencyStore _firstServer;
    private readonly RedisIdempotencyStore _secondServer;

    public RedisIdempotencyStoreTests(RedisFixture redis)
    {
        _redis = redis;
        _firstServer = new RedisIdempotencyStore(redis.CreateAccessor(_prefix));
        _secondServer = new RedisIdempotencyStore(redis.CreateAccessor(_prefix, isSecondServer: true));
    }

    private string RedisKey => $"{_prefix}idempotency:key";
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReserveAsync_WithConcurrentCallsOfTwoServers_ShouldHaveOneOwner()
    {
        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => (i % 2 == 0 ? _firstServer : _secondServer).ReserveAsync("key", $"{i}", _duration, CancellationToken)));

        // Assert
        var owner = results.Should().ContainSingle(r => r.State == IdempotencyReservationState.Acquired).Which;
        results.Where(r => r != owner).Should().OnlyContain(r => r.State == IdempotencyReservationState.InProgress && r.Fingerprint == owner.Fingerprint && r.OwnerToken == null);
        (await _redis.Database.KeyTimeToLiveAsync(RedisKey)).Should().BePositive().And.BeLessThanOrEqualTo(_duration);
    }

    [Fact]
    public async Task CompleteAsync_ShouldStoreTheResponseForAllServers()
    {
        // Arrange
        var reservation = await _firstServer.ReserveAsync("key", "print", _duration, CancellationToken);

        // Act
        var isCompleted = await _firstServer.CompleteAsync(reservation, _response, _retention, CancellationToken);
        var repeated = await _secondServer.ReserveAsync("key", "print", _duration, CancellationToken);

        // Assert
        isCompleted.Should().BeTrue();
        repeated.State.Should().Be(IdempotencyReservationState.Completed);
        repeated.Fingerprint.Should().Be("print");
        repeated.Response.Should().BeEquivalentTo(_response);
        (await _redis.Database.KeyTimeToLiveAsync(RedisKey)).Should().BeGreaterThan(_duration).And.BeLessThanOrEqualTo(_retention);
    }

    [Fact]
    public async Task ExpiredOwner_ShouldNotTouchTheReservationOfTheNextOwner()
    {
        // Arrange
        var first = await _firstServer.ReserveAsync("key", "print", TimeSpan.FromMilliseconds(100), CancellationToken);
        await _redis.WaitForExpirationAsync(RedisKey);
        var second = await _secondServer.ReserveAsync("key", "print", _duration, CancellationToken);

        // Act
        var isCompleted = await _firstServer.CompleteAsync(first, _response, _retention, CancellationToken);
        var isReleased = await _firstServer.ReleaseAsync(first, CancellationToken);
        var current = await _firstServer.ReserveAsync("key", "print", _duration, CancellationToken);

        // Assert
        second.State.Should().Be(IdempotencyReservationState.Acquired);
        isCompleted.Should().BeFalse();
        isReleased.Should().BeFalse();
        current.State.Should().Be(IdempotencyReservationState.InProgress);
        (await _secondServer.CompleteAsync(second, _response, _retention, CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public async Task CompleteAsync_AfterTheReservationExpired_ShouldNotStoreTheResponse()
    {
        // Arrange
        var reservation = await _firstServer.ReserveAsync("key", "print", TimeSpan.FromMilliseconds(100), CancellationToken);
        await _redis.WaitForExpirationAsync(RedisKey);

        // Act
        var isCompleted = await _firstServer.CompleteAsync(reservation, _response, _retention, CancellationToken);

        // Assert
        isCompleted.Should().BeFalse();
        (await _redis.Database.KeyExistsAsync(RedisKey)).Should().BeFalse();
    }

    [Fact]
    public async Task ReleaseAsync_ShouldOnlyDropAReservation()
    {
        // Arrange
        var first = await _firstServer.ReserveAsync("key", "print", _duration, CancellationToken);

        // Act
        var isReleased = await _firstServer.ReleaseAsync(first, CancellationToken);
        var second = await _secondServer.ReserveAsync("key", "print", _duration, CancellationToken);
        await _secondServer.CompleteAsync(second, _response, _retention, CancellationToken);
        var isReleasedAfterCompletion = await _secondServer.ReleaseAsync(second, CancellationToken);

        // Assert
        isReleased.Should().BeTrue();
        second.State.Should().Be(IdempotencyReservationState.Acquired);
        isReleasedAfterCompletion.Should().BeFalse();
        (await _redis.Database.KeyExistsAsync(RedisKey)).Should().BeTrue();
    }
}
