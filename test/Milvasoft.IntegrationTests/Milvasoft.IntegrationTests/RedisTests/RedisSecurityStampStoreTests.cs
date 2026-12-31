using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Milvasoft.Middlewares.Redis.SecurityStamp;
using Milvasoft.Middlewares.SecurityStamp;

namespace Milvasoft.IntegrationTests.RedisTests;

[Collection(nameof(RedisTestCollection))]
[Trait("Redis Integration Tests", "Integration tests for the Redis security stamp store.")]
public class RedisSecurityStampStoreTests
{
    private const string _userId = "1";

    private readonly RedisFixture _redis;
    private readonly string _prefix = RedisFixture.CreatePrefix();
    private readonly StampSource _source = new();
    private readonly RedisSecurityStampStore _firstServer;
    private readonly RedisSecurityStampStore _secondServer;

    public RedisSecurityStampStoreTests(RedisFixture redis)
    {
        _redis = redis;
        _firstServer = CreateStore(isSecondServer: false, TimeSpan.FromMinutes(1));
        _secondServer = CreateStore(isSecondServer: true, TimeSpan.FromMinutes(1));
    }

    private string RedisKey => $"{_prefix}security-stamp:{_userId}";
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetAsync_ShouldCacheTheStampForAllServers()
    {
        // Act
        var first = await _firstServer.GetAsync(_userId, CancellationToken);
        var second = await _secondServer.GetAsync(_userId, CancellationToken);

        // Assert
        first.Should().Be("old");
        second.Should().Be("old");
        _source.CallCount.Should().Be(1);
        (await _redis.Database.KeyTimeToLiveAsync(RedisKey)).Should().BeGreaterThan(TimeSpan.FromSeconds(10)).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task GetAsync_AfterTheCacheDuration_ShouldReadTheSourceAgain()
    {
        // Arrange
        var store = CreateStore(isSecondServer: false, TimeSpan.FromMilliseconds(100));
        await store.GetAsync(_userId, CancellationToken);
        _source.Stamp = "new";

        // Act
        await _redis.WaitForExpirationAsync(RedisKey);
        var stamp = await store.GetAsync(_userId, CancellationToken);

        // Assert
        stamp.Should().Be("new");
    }

    [Fact]
    public async Task InvalidateAsync_ShouldBeEffectiveOnAllServers()
    {
        // Arrange
        await _firstServer.GetAsync(_userId, CancellationToken);
        await _secondServer.GetAsync(_userId, CancellationToken);
        _source.Stamp = "new";

        // Act
        await _firstServer.InvalidateAsync(_userId, CancellationToken);

        // Assert
        (await _secondServer.GetAsync(_userId, CancellationToken)).Should().Be("new");
        (await _firstServer.GetAsync(_userId, CancellationToken)).Should().Be("new");
    }

    [Fact]
    public async Task InvalidateAsync_WhileAnotherServerReadsTheOldStamp_ShouldNotLetItIntoTheCache()
    {
        // Arrange
        var reader = _source.HoldNextRead();
        var reading = _secondServer.GetAsync(_userId, CancellationToken);
        await reader.HasRead;

        // Act
        _source.Stamp = "new";
        await _firstServer.InvalidateAsync(_userId, CancellationToken);
        reader.Continue();

        // Assert
        (await reading).Should().Be("new");
        ((string)await _redis.Database.StringGetAsync(RedisKey)).Should().EndWith("new");
    }

    [Fact]
    public async Task GetAsync_WhenItsLeaseWasReplacedAfterAnInvalidation_ShouldNotOverwriteTheNewStamp()
    {
        // Arrange
        var reader = _source.HoldNextRead();
        var reading = _secondServer.GetAsync(_userId, CancellationToken);
        await reader.HasRead;
        _source.Stamp = "new";
        await _firstServer.InvalidateAsync(_userId, CancellationToken);
        await _firstServer.GetAsync(_userId, CancellationToken);

        // Act
        reader.Continue();
        await reading;

        // Assert
        ((string)await _redis.Database.StringGetAsync(RedisKey)).Should().EndWith("new");
        (await _secondServer.GetAsync(_userId, CancellationToken)).Should().Be("new");
    }

    [Fact]
    public async Task GetAsync_WhileAnotherReaderHasTheLease_ShouldReadTheSourceAndLeaveTheLease()
    {
        // Arrange
        var reader = _source.HoldNextRead();
        var reading = _firstServer.GetAsync(_userId, CancellationToken);
        await reader.HasRead;
        var lease = await _redis.Database.StringGetAsync(RedisKey);

        // Act
        var stamp = await _secondServer.GetAsync(_userId, CancellationToken);
        var leaseAfterwards = await _redis.Database.StringGetAsync(RedisKey);
        var leaseDuration = await _redis.Database.KeyTimeToLiveAsync(RedisKey);
        reader.Continue();

        // Assert
        stamp.Should().Be("old");
        leaseAfterwards.Should().Be(lease);
        leaseDuration.Should().BePositive().And.BeLessThanOrEqualTo(TimeSpan.FromSeconds(10));
        (await reading).Should().Be("old");
    }

    [Fact]
    public async Task GetAsync_WithConcurrentReadsAndChanges_ShouldNeverReturnAStampOlderThanTheLastInvalidation()
    {
        // Arrange
        var invalidated = 0;
        _source.Stamp = "0";

        async Task ReadAsync(RedisSecurityStampStore store)
        {
            while (Volatile.Read(ref invalidated) < 100)
            {
                var minimum = Volatile.Read(ref invalidated);
                var stamp = int.Parse(await store.GetAsync(_userId, CancellationToken));

                stamp.Should().BeGreaterThanOrEqualTo(minimum);
            }
        }

        async Task ChangeAsync()
        {
            for (var i = 1; i <= 100; i++)
            {
                _source.Stamp = $"{i}";
                await _firstServer.InvalidateAsync(_userId, CancellationToken);
                Volatile.Write(ref invalidated, i);
            }
        }

        // Act
        var readers = Enumerable.Range(0, 8).Select(i => ReadAsync(i % 2 == 0 ? _firstServer : _secondServer)).ToList();
        await Task.WhenAll([.. readers, ChangeAsync()]);

        // Assert
        (await _secondServer.GetAsync(_userId, CancellationToken)).Should().Be("100");
    }

    private RedisSecurityStampStore CreateStore(bool isSecondServer, TimeSpan cacheDuration)
        => new(_redis.CreateAccessor(_prefix, isSecondServer),
               _source,
               Options.Create(new SecurityStampOptions { CacheDuration = cacheDuration }),
               NullLogger<RedisSecurityStampStore>.Instance);

    private sealed class StampSource : ISecurityStampSource
    {
        private volatile string _stamp = "old";
        private HeldRead _heldRead;
        private int _callCount;

        public string Stamp { get => _stamp; set => _stamp = value; }
        public int CallCount => _callCount;

        public HeldRead HoldNextRead() => _heldRead = new HeldRead();

        public async Task<string> GetSecurityStampAsync(string userId, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _callCount);

            var stamp = Stamp;
            var heldRead = Interlocked.Exchange(ref _heldRead, null);

            if (heldRead != null)
                await heldRead.WaitAsync();

            return stamp;
        }
    }

    /// <summary>
    /// Read that has its value but does not return it before <see cref="Continue"/>.
    /// </summary>
    private sealed class HeldRead
    {
        private readonly TaskCompletionSource _hasRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _continue = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task HasRead => _hasRead.Task;

        public void Continue() => _continue.SetResult();

        public Task WaitAsync()
        {
            _hasRead.SetResult();

            return _continue.Task;
        }
    }
}
