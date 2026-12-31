using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Caching.Redis.Options;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.Middlewares.Redis;
using Milvasoft.Middlewares.Redis.Idempotency;
using Milvasoft.UnitTests.TestHelpers;
using Moq;
using StackExchange.Redis;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares idempotency store unit tests.")]
public class IdempotencyStoreTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _retention = TimeSpan.FromHours(1);
    private static readonly IdempotentResponse _response = new() { StatusCode = 201, ContentType = "text/plain", Body = [1, 2, 3] };

    private readonly ManualTimeProvider _time = new();
    private readonly InMemoryIdempotencyStore _store;

    public IdempotencyStoreTests()
    {
        _store = new InMemoryIdempotencyStore(_time);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    #region In memory

    [Fact]
    public async Task ReserveAsync_WithConcurrentCalls_ShouldHaveOneOwner()
    {
        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() => _store.ReserveAsync("key", $"{i}", _duration), CancellationToken)));

        // Assert
        var owner = results.Should().ContainSingle(r => r.State == IdempotencyReservationState.Acquired).Which;
        results.Where(r => r != owner).Should().OnlyContain(r => r.State == IdempotencyReservationState.InProgress
                                                                 && r.Fingerprint == owner.Fingerprint
                                                                 && r.OwnerToken == null);
    }

    [Fact]
    public async Task CompleteAsync_ShouldStoreTheResponseForTheRetentionPeriod()
    {
        // Arrange
        var reservation = await _store.ReserveAsync("key", "print", _duration, CancellationToken);

        // Act
        var completed = await _store.CompleteAsync(reservation, _response, _retention, CancellationToken);
        _time.Advance(_retention - TimeSpan.FromTicks(1));
        var before = await _store.ReserveAsync("key", "print", _duration, CancellationToken);
        _time.Advance(TimeSpan.FromTicks(1));
        var after = await _store.ReserveAsync("key", "print", _duration, CancellationToken);

        // Assert
        completed.Should().BeTrue();
        before.State.Should().Be(IdempotencyReservationState.Completed);
        before.Fingerprint.Should().Be("print");
        before.Response.Should().BeSameAs(_response);
        after.State.Should().Be(IdempotencyReservationState.Acquired);
    }

    [Fact]
    public async Task ExpiredOwner_ShouldNotTouchTheReservationOfTheNextOwner()
    {
        // Arrange
        var first = await _store.ReserveAsync("key", "print", _duration, CancellationToken);
        _time.Advance(_duration);
        var second = await _store.ReserveAsync("key", "print", _duration, CancellationToken);

        // Act
        var completed = await _store.CompleteAsync(first, _response, _retention, CancellationToken);
        var released = await _store.ReleaseAsync(first, CancellationToken);
        var current = await _store.ReserveAsync("key", "print", _duration, CancellationToken);

        // Assert
        second.State.Should().Be(IdempotencyReservationState.Acquired);
        completed.Should().BeFalse();
        released.Should().BeFalse();
        current.State.Should().Be(IdempotencyReservationState.InProgress);
        (await _store.CompleteAsync(second, _response, _retention, CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public async Task ReleaseAsync_ShouldOnlyDropAReservation()
    {
        // Arrange
        var reservation = await _store.ReserveAsync("key", "print", _duration, CancellationToken);

        // Act
        var released = await _store.ReleaseAsync(reservation, CancellationToken);
        var next = await _store.ReserveAsync("key", "print", _duration, CancellationToken);
        await _store.CompleteAsync(next, _response, _retention, CancellationToken);
        var releasedAfterCompletion = await _store.ReleaseAsync(next, CancellationToken);

        // Assert
        released.Should().BeTrue();
        next.State.Should().Be(IdempotencyReservationState.Acquired);
        releasedAfterCompletion.Should().BeFalse();
    }

    #endregion

    #region Redis

    [Fact]
    public async Task RedisStore_WhenDisconnected_ShouldThrowWithoutSendingACommand()
    {
        // Arrange
        var database = new Mock<IDatabase>();
        var store = CreateRedisStore(database, isConnected: false);
        var reservation = IdempotencyReservation.Acquired("key", "print");

        // Act & Assert
        await store.Invoking(s => s.ReserveAsync("key", "print", _duration, CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        await store.Invoking(s => s.CompleteAsync(reservation, _response, _retention, CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        await store.Invoking(s => s.ReleaseAsync(reservation, CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        database.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task RedisStore_ShouldUseThePrefixOfTheAccessor()
    {
        // Arrange
        var keys = new List<RedisKey>();
        var database = new Mock<IDatabase>();
        database.Setup(d => d.ScriptEvaluateAsync(It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
                .Callback((string _, RedisKey[] scriptKeys, RedisValue[] _, CommandFlags _) => keys.AddRange(scriptKeys))
                .ReturnsAsync(RedisResult.Create(RedisValue.Null));
        var store = CreateRedisStore(database);

        // Act
        var reservation = await store.ReserveAsync("abc", "print", _duration, CancellationToken);

        // Assert
        reservation.State.Should().Be(IdempotencyReservationState.Acquired);
        keys.Should().Equal("app:idempotency:abc");
    }

    [Fact]
    public async Task RedisStore_WhenTheAnswerDoesNotArrive_ShouldReleaseItsReservationAndThrow()
    {
        // Arrange
        var calls = new List<(RedisValue Pending, CommandFlags Flags)>();
        var database = new Mock<IDatabase>();
        database.Setup(d => d.ScriptEvaluateAsync(It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
                .Callback((string _, RedisKey[] _, RedisValue[] values, CommandFlags flags) => calls.Add((values[0], flags)))
                .ThrowsAsync(new TimeoutException());
        var store = CreateRedisStore(database);

        // Act
        Func<Task<IdempotencyReservation>> act = () => store.ReserveAsync("abc", "print", _duration, CancellationToken);

        // Assert
        await act.Should().ThrowAsync<TimeoutException>();
        calls.Should().HaveCount(2);
        calls[1].Pending.Should().Be(calls[0].Pending);
        calls[1].Flags.Should().Be(CommandFlags.FireAndForget);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("")]
    public Task RedisStore_WithACorruptValue_ShouldThrowInsteadOfAcquiring(string value)
    {
        // Arrange
        var database = new Mock<IDatabase>();
        database.Setup(d => d.ScriptEvaluateAsync(It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
                .ReturnsAsync(RedisResult.Create((RedisValue)value));
        var store = CreateRedisStore(database);

        // Act
        Func<Task<IdempotencyReservation>> act = () => store.ReserveAsync("abc", "print", _duration, CancellationToken);

        // Assert
        return act.Should().ThrowAsync<System.Text.Json.JsonException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddMilvaRedisIdempotencyStore_ShouldWinInAnyOrder(bool redisFirst)
    {
        // Arrange
        var services = new ServiceCollection().AddSingleton(Mock.Of<IRedisAccessor>());

        // Act
        if (redisFirst)
            services.AddMilvaRedisIdempotencyStore().AddMilvaInMemoryIdempotencyStore();
        else
            services.AddMilvaInMemoryIdempotencyStore().AddMilvaRedisIdempotencyStore();

        // Assert
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetServices<IIdempotencyStore>().Should().ContainSingle().Which.Should().BeOfType<RedisIdempotencyStore>();
    }

    private static RedisIdempotencyStore CreateRedisStore(Mock<IDatabase> database, bool isConnected = true)
    {
        var multiplexer = new Mock<IConnectionMultiplexer>();
        multiplexer.Setup(m => m.IsConnected).Returns(isConnected);
        multiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);

        return new RedisIdempotencyStore(new RedisAccessor(multiplexer.Object, new RedisCachingOptions { KeyPrefix = "app:" }));
    }

    #endregion
}
