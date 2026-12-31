using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Caching.Redis.Options;
using Milvasoft.Middlewares.Redis;
using Milvasoft.Middlewares.Redis.SecurityStamp;
using Milvasoft.Middlewares.SecurityStamp;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using Milvasoft.UnitTests.TestHelpers;
using Moq;
using StackExchange.Redis;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares security stamp store unit tests.")]
public class SecurityStampStoreTests
{
    private const string _userId = "1";

    private readonly ManualTimeProvider _time = new();
    private readonly TestSecurityStampSource _source = new();

    public SecurityStampStoreTests()
    {
        _source.Stamps[_userId] = "old";
        _source.Stamps["2"] = "other";
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    #region In memory

    [Fact]
    public async Task GetAsync_ShouldCacheTheStampForTheCacheDuration()
    {
        // Arrange
        var store = CreateInMemoryStore();
        await store.GetAsync(_userId, CancellationToken);
        _source.Stamps[_userId] = "new";

        // Act
        _time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
        var before = await store.GetAsync(_userId, CancellationToken);
        _time.Advance(TimeSpan.FromTicks(1));
        var after = await store.GetAsync(_userId, CancellationToken);

        // Assert
        before.Should().Be("old");
        after.Should().Be("new");
        _source.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_WithoutCacheDuration_ShouldReadTheSourceEveryTime()
    {
        // Arrange
        var store = CreateInMemoryStore(o => o.CacheDuration = TimeSpan.Zero);

        // Act
        await store.GetAsync(_userId, CancellationToken);
        await store.GetAsync(_userId, CancellationToken);

        // Assert
        _source.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_WithUnknownUser_ShouldReturnNullAndNotCacheIt()
    {
        // Arrange
        var store = CreateInMemoryStore();

        // Act
        var unknown = await store.GetAsync("3", CancellationToken);
        _source.Stamps["3"] = "created";
        var created = await store.GetAsync("3", CancellationToken);

        // Assert
        unknown.Should().BeNull();
        created.Should().Be("created");
    }

    [Fact]
    public async Task InvalidateAsync_ShouldDropOnlyTheStampOfTheUser()
    {
        // Arrange
        var store = CreateInMemoryStore();
        await store.GetAsync(_userId, CancellationToken);
        await store.GetAsync("2", CancellationToken);
        _source.Stamps[_userId] = "new";

        // Act
        await store.InvalidateAsync(_userId, CancellationToken);

        // Assert
        (await store.GetAsync(_userId, CancellationToken)).Should().Be("new");
        (await store.GetAsync("2", CancellationToken)).Should().Be("other");
        _source.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task InvalidateAsync_WhileTheOldStampIsRead_ShouldNotLetItIntoTheCache()
    {
        // Arrange
        var store = CreateInMemoryStore();
        var oldStampWasRead = new TaskCompletionSource();
        var continueReading = new TaskCompletionSource();

        _source.AfterRead = call =>
        {
            if (call > 1)
                return Task.CompletedTask;

            oldStampWasRead.SetResult();

            return continueReading.Task;
        };

        // Act
        var reading = store.GetAsync(_userId, CancellationToken);
        await oldStampWasRead.Task;
        _source.Stamps[_userId] = "new";
        await store.InvalidateAsync(_userId, CancellationToken);
        continueReading.SetResult();

        // Assert
        (await reading).Should().Be("new");
        (await store.GetAsync(_userId, CancellationToken)).Should().Be("new");
        _source.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_WhenTheUserIsInvalidatedDuringEveryRead_ShouldEndWithoutCaching()
    {
        // Arrange
        var store = CreateInMemoryStore();
        _source.AfterRead = _ => store.InvalidateAsync(_userId, CancellationToken);

        // Act
        await store.GetAsync(_userId, CancellationToken);
        var callCount = _source.CallCount;
        _source.AfterRead = _ => Task.CompletedTask;
        await store.GetAsync(_userId, CancellationToken);

        // Assert
        callCount.Should().Be(3);
        _source.CallCount.Should().Be(4);
    }

    [Fact]
    public async Task GetAsync_WithConcurrentReadsAndChanges_ShouldNeverReturnAStampOlderThanTheLastInvalidation()
    {
        // Arrange
        var store = CreateInMemoryStore();
        var invalidated = 0;
        _source.Stamps[_userId] = "0";
        _source.AfterRead = async _ => await Task.Yield();

        async Task ReadAsync()
        {
            while (Volatile.Read(ref invalidated) < 200)
            {
                var minimum = Volatile.Read(ref invalidated);
                var stamp = int.Parse(await store.GetAsync(_userId, CancellationToken));

                stamp.Should().BeGreaterThanOrEqualTo(minimum);
            }
        }

        async Task ChangeAsync()
        {
            for (var i = 1; i <= 200; i++)
            {
                _source.Stamps[_userId] = $"{i}";
                await store.InvalidateAsync(_userId, CancellationToken);
                Volatile.Write(ref invalidated, i);
                await Task.Yield();
            }
        }

        // Act
        var readers = Enumerable.Range(0, 8).Select(_ => Task.Run(ReadAsync, CancellationToken)).ToList();
        await Task.WhenAll([.. readers, Task.Run(ChangeAsync, CancellationToken)]);

        // Assert
        (await store.GetAsync(_userId, CancellationToken)).Should().Be("200");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Stores_WithoutUserId_ShouldThrow(string userId)
    {
        // Arrange
        ISecurityStampStore[] stores = [CreateInMemoryStore(), CreateRedisStore(new FakeRedis())];

        // Act & Assert
        foreach (var store in stores)
        {
            await store.Invoking(s => s.GetAsync(userId, CancellationToken)).Should().ThrowAsync<ArgumentException>();
            await store.Invoking(s => s.InvalidateAsync(userId, CancellationToken)).Should().ThrowAsync<ArgumentException>();
        }
    }

    private ISecurityStampStore CreateInMemoryStore(Action<SecurityStampOptions> configure = null)
    {
        var provider = new ServiceCollection().AddSingleton<TimeProvider>(_time)
                                              .AddMilvaSecurityStampValidation<TestSecurityStampSource>(configure)
                                              .AddSingleton<ISecurityStampSource>(_source)
                                              .BuildServiceProvider();

        return provider.CreateScope().ServiceProvider.GetRequiredService<ISecurityStampStore>();
    }

    #endregion

    #region Redis

    [Fact]
    public async Task RedisStore_ShouldCacheTheStampUnderThePrefixedKey()
    {
        // Arrange
        var redis = new FakeRedis();
        var store = CreateRedisStore(redis);

        // Act
        var first = await store.GetAsync(_userId, CancellationToken);
        var second = await store.GetAsync(_userId, CancellationToken);

        // Assert
        first.Should().Be("old");
        second.Should().Be("old");
        _source.CallCount.Should().Be(1);
        redis.Values.Should().ContainKey("app:security-stamp:1").And.HaveCount(1);
    }

    [Fact]
    public async Task RedisStore_WhenInvalidatedWhileTheOldStampIsRead_ShouldNotCacheIt()
    {
        // Arrange
        var redis = new FakeRedis();
        var store = CreateRedisStore(redis);

        _source.AfterRead = async call =>
        {
            if (call > 1)
                return;

            _source.Stamps[_userId] = "new";
            await store.InvalidateAsync(_userId, CancellationToken);
        };

        // Act
        var stamp = await store.GetAsync(_userId, CancellationToken);

        // Assert
        stamp.Should().Be("new");
        redis.Values.Should().ContainSingle().Which.Value.ToString().Should().EndWith("new");
    }

    [Fact]
    public async Task RedisStore_WithTheLeaseOfAnotherReader_ShouldReadTheSourceAndKeepTheLease()
    {
        // Arrange
        var redis = new FakeRedis();
        var store = CreateRedisStore(redis);
        redis.Values["app:security-stamp:1"] = "L|other";

        // Act
        var stamp = await store.GetAsync(_userId, CancellationToken);

        // Assert
        stamp.Should().Be("old");
        redis.Values["app:security-stamp:1"].ToString().Should().Be("L|other");
    }

    [Fact]
    public async Task RedisStore_WhenDisconnected_ShouldReadTheSourceAndRefuseToInvalidate()
    {
        // Arrange
        var redis = new FakeRedis { IsConnected = false };
        var store = CreateRedisStore(redis);

        // Act
        var stamp = await store.GetAsync(_userId, CancellationToken);

        // Assert
        stamp.Should().Be("old");
        await store.Invoking(s => s.InvalidateAsync(_userId, CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        redis.Values.Should().BeEmpty();
    }

    [Fact]
    public async Task RedisStore_WhenCommandsFail_ShouldReadTheSourceAndRefuseToInvalidate()
    {
        // Arrange
        var redis = new FakeRedis { Failure = new TimeoutException() };
        var store = CreateRedisStore(redis);

        // Act
        var stamp = await store.GetAsync(_userId, CancellationToken);

        // Assert
        stamp.Should().Be("old");
        await store.Invoking(s => s.InvalidateAsync(_userId, CancellationToken)).Should().ThrowAsync<TimeoutException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddMilvaRedisSecurityStampStore_ShouldWinInAnyOrder(bool redisFirst)
    {
        // Arrange
        var services = new ServiceCollection().AddLogging().AddSingleton(Mock.Of<IRedisAccessor>());

        // Act
        if (redisFirst)
            services.AddMilvaRedisSecurityStampStore().AddMilvaSecurityStampValidation<TestSecurityStampSource>();
        else
            services.AddMilvaSecurityStampValidation<TestSecurityStampSource>().AddMilvaRedisSecurityStampStore();

        // Assert
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetServices<ISecurityStampStore>().Should().ContainSingle().Which.Should().BeOfType<RedisSecurityStampStore>();
    }

    private RedisSecurityStampStore CreateRedisStore(FakeRedis redis)
        => new(redis.CreateAccessor(), _source, Options.Create(new SecurityStampOptions()), NullLogger<RedisSecurityStampStore>.Instance);

    /// <summary>
    /// Does what the scripts of the store do. The scripts themselves run in the integration tests.
    /// </summary>
    private sealed class FakeRedis
    {
        public Dictionary<string, RedisValue> Values { get; } = [];
        public bool IsConnected { get; init; } = true;
        public Exception Failure { get; init; }

        public RedisAccessor CreateAccessor()
        {
            var database = new Mock<IDatabase>();
            database.Setup(d => d.ScriptEvaluateAsync(It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
                    .Returns((string _, RedisKey[] keys, RedisValue[] values, CommandFlags _) => Run(() => values.Length == 2 ? Read(keys[0], values[0]) : Cache(keys[0], values[0], values[1])));
            database.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
                    .Returns((RedisKey key, CommandFlags _) => Run(() => Values.Remove(key)));

            var multiplexer = new Mock<IConnectionMultiplexer>();
            multiplexer.Setup(m => m.IsConnected).Returns(IsConnected);
            multiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);

            return new RedisAccessor(multiplexer.Object, new RedisCachingOptions { KeyPrefix = "app:" });
        }

        private Task<T> Run<T>(Func<T> command) => Failure == null ? Task.FromResult(command()) : Task.FromException<T>(Failure);

        private RedisResult Read(string key, RedisValue lease)
        {
            if (Values.TryAdd(key, lease))
                return RedisResult.Create(lease);

            return RedisResult.Create(Values[key].ToString().StartsWith("S|", StringComparison.Ordinal) ? Values[key] : RedisValue.Null);
        }

        private RedisResult Cache(string key, RedisValue lease, RedisValue stamp)
        {
            if (!Values.TryGetValue(key, out var value) || value != lease)
                return RedisResult.Create((RedisValue)0);

            Values[key] = stamp;

            return RedisResult.Create((RedisValue)1);
        }
    }

    #endregion
}
