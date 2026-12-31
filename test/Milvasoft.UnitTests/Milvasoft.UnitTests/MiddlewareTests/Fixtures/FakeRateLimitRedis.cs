using Milvasoft.Caching.Redis;
using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Caching.Redis.Options;
using Moq;
using StackExchange.Redis;
using System.Collections.Concurrent;

namespace Milvasoft.UnitTests.MiddlewareTests.Fixtures;

/// <summary>
/// Counts the permits by key like the script of the rate limiter, with one endless window. The script itself runs in the integration tests.
/// </summary>
public sealed class FakeRateLimitRedis
{
    public FakeRateLimitRedis()
    {
        var database = new Mock<IDatabase>();
        database.Setup(d => d.ScriptEvaluateAsync(It.IsAny<string>(), It.IsAny<RedisKey[]>(), It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
                .Returns((string _, RedisKey[] keys, RedisValue[] values, CommandFlags _) => Command(keys[0], values));

        var multiplexer = new Mock<IConnectionMultiplexer>();
        multiplexer.Setup(m => m.IsConnected).Returns(() => IsConnected);
        multiplexer.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);

        Accessor = new RedisAccessor(multiplexer.Object, new RedisCachingOptions { KeyPrefix = "app:" });
        Command = (key, values) => Task.FromResult(Acquire(key, values));
    }

    public IRedisAccessor Accessor { get; }
    public bool IsConnected { get; set; } = true;
    public long RemainingMilliseconds { get; set; } = 1500;
    public Func<string, RedisValue[], Task<RedisResult>> Command { get; set; }
    public ConcurrentDictionary<string, int> Counts { get; } = new();

    private RedisResult Acquire(string key, RedisValue[] values)
    {
        lock (Counts)
        {
            var count = Counts.GetValueOrDefault(key);
            var isAllowed = count + Math.Max((int)values[2], 1) <= (int)values[0];

            if (isAllowed)
                Counts[key] = count + (int)values[2];

            return RedisResult.Create([(RedisValue)(isAllowed ? 1 : 0), RemainingMilliseconds]);
        }
    }
}
