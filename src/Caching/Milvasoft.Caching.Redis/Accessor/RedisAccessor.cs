using Milvasoft.Caching.Redis.Accessor;
using Milvasoft.Caching.Redis.Options;
using Newtonsoft.Json;
using StackExchange.Redis;
using StackExchange.Redis.KeyspaceIsolation;
using System.Net;

namespace Milvasoft.Caching.Redis;

/// <summary>
/// Provides redis cache operations.
/// </summary>
/// <remarks>
/// The injected <see cref="IConnectionMultiplexer"/> is shared (DI singleton) and owned by the container.
/// This accessor never closes, disposes or replaces it. StackExchange.Redis reconnects automatically after connection failures.
/// </remarks>
public partial class RedisAccessor : IRedisAccessor
{
    private const int _scanPageSize = 500;

    private readonly IConnectionMultiplexer _client;
    private readonly IDatabase _database;

    /// <summary>
    /// Initializes new instance of <see cref="RedisAccessor"/> with the shared <paramref name="connectionMultiplexer"/>.
    /// </summary>
    /// <param name="connectionMultiplexer">Shared connection multiplexer. It is not owned by the accessor.</param>
    public RedisAccessor(IConnectionMultiplexer connectionMultiplexer) : this(connectionMultiplexer, null)
    {
    }

    /// <summary>
    /// Initializes new instance of <see cref="RedisAccessor"/> with the shared <paramref name="connectionMultiplexer"/> and the key
    /// prefix of <paramref name="options"/>.
    /// </summary>
    /// <param name="connectionMultiplexer">Shared connection multiplexer. It is not owned by the accessor.</param>
    /// <param name="options">Caching options. When null, no prefix is used.</param>
    public RedisAccessor(IConnectionMultiplexer connectionMultiplexer, ICacheOptions<RedisCachingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(connectionMultiplexer);

        _client = connectionMultiplexer;
        KeyPrefix = (options as RedisCachingOptions)?.KeyPrefix ?? string.Empty;
        _database = WithKeyPrefix(_client.GetDatabase());
    }

    /// <summary>
    /// Prefix of the keys of this accessor, see <see cref="RedisCachingOptions.KeyPrefix"/>. Empty when there is none.
    /// </summary>
    public string KeyPrefix { get; }

    /// <summary>
    /// Gets redis client connection state.
    /// </summary>
    /// <returns></returns>
    public bool IsConnected() => _client.IsConnected;

    /// <summary>
    /// Gets redis database. Keys used through it get <see cref="KeyPrefix"/>.
    /// </summary>
    /// <returns></returns>
    public IDatabase GetDatabase(int db = -1, object asyncState = null) => WithKeyPrefix(_client.GetDatabase(db, asyncState));

    /// <summary>
    /// Gets redis server. Server commands do not apply <see cref="KeyPrefix"/>.
    /// </summary>
    /// <returns></returns>
    public IServer GetServer(string host, int port, object asyncState = null) => _client.GetServer(host, port, asyncState);

    /// <summary>
    /// Gets redis server.
    /// </summary>
    /// <returns></returns>
    public IServer GetServer(EndPoint endpoint, object asyncState = null) => _client.GetServer(endpoint, asyncState);

    #region Data Operations

    /// <summary>
    /// Gets <paramref name="key"/>'s value.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="key"></param>
    /// <returns></returns>
    public T Get<T>(string key) where T : class => ToObject<T>((string)_database.StringGet(key));

    /// <summary>
    /// Gets <paramref name="key"/>'s value.
    /// </summary>
    /// <param name="key"></param>
    /// <returns></returns>
    public string Get(string key) => _database.StringGet(key);

    /// <summary>
    /// Gets <paramref name="keys"/> values. Missing keys and values that cannot be deserialized to <typeparamref name="T"/> are skipped,
    /// so the result is not positionally aligned with <paramref name="keys"/>.
    /// </summary>
    /// <returns></returns>
    public IEnumerable<T> Get<T>(IEnumerable<string> keys)
    {
        var redisKeys = ToRedisKeys(keys);

        if (redisKeys.Length == 0)
            return [];

        return DeserializeValues<T>(_database.StringGet(redisKeys));
    }

    /// <summary>
    /// Gets <paramref name="keys"/> values. Null or whitespace keys are ignored and duplicate keys are queried once.
    /// </summary>
    /// <returns></returns>
    public RedisValue[] Get(IEnumerable<string> keys)
    {
        var redisKeys = ToRedisKeys(keys);

        if (redisKeys.Length == 0)
            return [];

        return _database.StringGet(redisKeys) ?? [];
    }

    /// <summary>
    /// Sets <paramref name="value"/> with <paramref name="key"/>.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public bool Set(string key, string value) => _database.StringSet(key, value);

    /// <summary>
    /// Sets <paramref name="value"/> with <paramref name="key"/>.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="key"></param>
    /// <param name="value"></param>
    public bool Set<T>(string key, T value) where T : class => _database.StringSet(key, ToJson(value));

    /// <summary>
    /// Sets <paramref name="value"/> to <paramref name="key"/> with <paramref name="expiration"/>.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="value"></param>
    /// <param name="expiration">Relative time to live. If null, the key does not expire.</param>
    /// <returns></returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="expiration"/> is zero or negative.</exception>
    public bool Set(string key, object value, TimeSpan? expiration)
    {
        if (!expiration.HasValue)
            return _database.StringSet(key, ToJson(value));

        return _database.StringSet(key, ToJson(value), new Expiration(EnsurePositive(expiration.Value)));
    }

    /// <summary>
    /// Removes <paramref name="key"/> and value.
    /// </summary>
    /// <param name="key"></param>
    public bool Remove(string key) => _database.KeyDelete(key);

    /// <summary>
    /// Checks if there is a <paramref name="key"/> in database.
    /// </summary>
    /// <param name="key"></param>
    public bool KeyExists(string key) => _database.KeyExists(key);

    /// <summary>
    /// Sets timeout on <paramref name="key"/>.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="expiration">Relative time to live. It is a duration and is never time zone converted.</param>
    /// <returns></returns>
    public bool KeyExpire(string key, TimeSpan expiration) => _database.KeyExpire(key, expiration);

    /// <summary>
    /// Sets timeout on <paramref name="key"/>.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="expiration">
    /// Absolute expiration time. Its <see cref="DateTime.Kind"/> must be <see cref="DateTimeKind.Utc"/> or <see cref="DateTimeKind.Local"/>.
    /// If null, the existing timeout is removed and the key becomes persistent.
    /// </param>
    /// <returns></returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="expiration"/> kind is <see cref="DateTimeKind.Unspecified"/>.</exception>
    public bool KeyExpire(string key, DateTime? expiration) => _database.KeyExpire(key, EnsureKindSpecified(expiration));

    /// <summary>
    /// Removes all keys of the accessor's database on every connected primary server.
    /// The multiplexer must be configured with <see cref="ConfigurationOptions.AllowAdmin"/> at startup.
    /// With a <see cref="KeyPrefix"/>, only the keys that start with it are searched and removed and admin mode is not needed.
    /// </summary>
    /// <returns></returns>
    public void Purge()
    {
        foreach (var server in GetConnectedPrimaryServers())
        {
            if (KeyPrefix.Length == 0)
            {
                server.FlushDatabase(_database.Database);
                continue;
            }

            // Scanned keys already contain the prefix, so they are deleted through the database without it.
            var database = _client.GetDatabase();

            foreach (var keys in server.Keys(database.Database, PrefixPattern(), _scanPageSize).Chunk(_scanPageSize))
                foreach (var slotKeys in GroupBySlot(keys))
                    database.KeyDelete(slotKeys);
        }
    }

    #endregion

    private IDatabase WithKeyPrefix(IDatabase database) => KeyPrefix.Length == 0 ? database : database.WithKeyPrefix(KeyPrefix);

    // The prefix is matched literally, so the characters that are wildcards in a scan pattern are escaped.
    private RedisValue PrefixPattern()
        => $"{KeyPrefix.Replace("\\", "\\\\").Replace("*", "\\*").Replace("?", "\\?").Replace("[", "\\[").Replace("]", "\\]")}*";

    // A cluster rejects a command whose keys are in different slots.
    private IEnumerable<RedisKey[]> GroupBySlot(RedisKey[] keys) => keys.GroupBy(_client.GetHashSlot).Select(group => group.ToArray());

    private IServer[] GetConnectedPrimaryServers()
    {
        var servers = _client.GetServers().Where(server => server.IsConnected && !server.IsReplica).ToArray();

        if (servers.Length == 0)
            throw new InvalidOperationException("There is no connected primary redis server.");

        return servers;
    }

    private static RedisKey[] ToRedisKeys(IEnumerable<string> keys)
    {
        if (keys == null)
            return [];

        return [.. keys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct().Select(k => (RedisKey)k)];
    }

    private static List<T> DeserializeValues<T>(RedisValue[] values)
    {
        var result = new List<T>(values?.Length ?? 0);

        if (values == null)
            return result;

        foreach (var value in values)
        {
            if (!value.HasValue)
                continue;

            try
            {
                var deserialized = JsonConvert.DeserializeObject<T>(value!);

                if (deserialized is not null)
                    result.Add(deserialized);
            }
            catch (JsonException)
            {
                // A cache entry that cannot be read as T is treated as a cache miss.
            }
        }

        return result;
    }

    private static TimeSpan EnsurePositive(TimeSpan expiration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(expiration, TimeSpan.Zero);

        return expiration;
    }

    private static DateTime? EnsureKindSpecified(DateTime? expiration)
    {
        if (expiration?.Kind == DateTimeKind.Unspecified)
            throw new ArgumentException("Expiration date kind must be Utc or Local.", nameof(expiration));

        return expiration;
    }
}
