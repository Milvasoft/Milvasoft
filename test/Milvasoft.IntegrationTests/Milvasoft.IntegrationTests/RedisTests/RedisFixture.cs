using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Options;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Milvasoft.IntegrationTests.RedisTests;

/// <summary>
/// Redis container with two connections, which stand for two servers of an application.
/// </summary>
public sealed class RedisFixture : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").WithCleanUp(true).Build();
    private ConnectionMultiplexer _firstConnection;
    private ConnectionMultiplexer _secondConnection;

    /// <summary>
    /// Database without a prefix, to look at the real keys.
    /// </summary>
    public IDatabase Database => _firstConnection.GetDatabase();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        _firstConnection = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
        _secondConnection = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
    }

    /// <summary>
    /// Returns a prefix no other test uses.
    /// </summary>
    public static string CreatePrefix() => $"{Guid.NewGuid():N}:";

    public RedisAccessor CreateAccessor(string prefix, bool isSecondServer = false)
        => new(isSecondServer ? _secondConnection : _firstConnection, new RedisCachingOptions { KeyPrefix = prefix });

    /// <summary>
    /// Waits until Redis has dropped the key.
    /// </summary>
    public async Task WaitForExpirationAsync(string key)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        while (await Database.KeyExistsAsync(key))
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (_firstConnection != null)
            await _firstConnection.DisposeAsync();

        if (_secondConnection != null)
            await _secondConnection.DisposeAsync();

        await _container.DisposeAsync();
    }
}
