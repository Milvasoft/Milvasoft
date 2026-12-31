using System.Collections.Concurrent;

namespace Milvasoft.Middlewares.Internal;

/// <summary>
/// Thread safe dictionary whose entries expire. Times are measured with the monotonic timestamp of the time provider, so a change of
/// the system clock does not affect them. Expired entries are removed while new ones are added.
/// </summary>
/// <typeparam name="TValue">Type of the values.</typeparam>
/// <param name="timeProvider">Source of the time.</param>
internal sealed class ExpiringDictionary<TValue>(TimeProvider timeProvider) where TValue : class
{
    private static readonly TimeSpan _sweepInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider = timeProvider;
    private long _lastSweep = timeProvider.GetTimestamp();

    private sealed class Entry(TValue value, long createdAt, TimeSpan lifetime)
    {
        public TValue Value { get; } = value;
        public long CreatedAt { get; } = createdAt;
        public TimeSpan Lifetime { get; } = lifetime;
    }

    /// <summary>
    /// Returns the value of the key, or null.
    /// </summary>
    internal TValue Get(string key) => _entries.TryGetValue(key, out var entry) && !IsExpired(entry) ? entry.Value : null;

    /// <summary>
    /// Adds the value when the key has none.
    /// </summary>
    /// <returns>Null when the value was added, otherwise the existing value.</returns>
    internal TValue AddOrGetExisting(string key, TValue value, TimeSpan lifetime)
    {
        Sweep();

        var entry = CreateEntry(value, lifetime);

        while (true)
        {
            if (_entries.TryAdd(key, entry))
                return null;

            if (!_entries.TryGetValue(key, out var existing))
                continue;

            if (!IsExpired(existing))
                return existing.Value;

            if (_entries.TryUpdate(key, entry, existing))
                return null;
        }
    }

    /// <summary>
    /// Adds or replaces the value of the key.
    /// </summary>
    internal void Set(string key, TValue value, TimeSpan lifetime)
    {
        Sweep();

        _entries[key] = CreateEntry(value, lifetime);
    }

    /// <summary>
    /// Replaces the value of the key only when the current one matches.
    /// </summary>
    internal bool TryReplace(string key, Func<TValue, bool> isExpected, TValue value, TimeSpan lifetime)
        => _entries.TryGetValue(key, out var existing)
           && !IsExpired(existing)
           && isExpected(existing.Value)
           && _entries.TryUpdate(key, CreateEntry(value, lifetime), existing);

    /// <summary>
    /// Removes the key only when its current value matches.
    /// </summary>
    internal bool TryRemove(string key, Func<TValue, bool> isExpected)
        => _entries.TryGetValue(key, out var existing)
           && !IsExpired(existing)
           && isExpected(existing.Value)
           && _entries.TryRemove(KeyValuePair.Create(key, existing));

    /// <summary>
    /// Removes the key.
    /// </summary>
    internal void Remove(string key) => _entries.TryRemove(key, out _);

    private Entry CreateEntry(TValue value, TimeSpan lifetime) => new(value, _timeProvider.GetTimestamp(), lifetime);

    private bool IsExpired(Entry entry) => _timeProvider.GetElapsedTime(entry.CreatedAt) >= entry.Lifetime;

    private void Sweep()
    {
        var lastSweep = Volatile.Read(ref _lastSweep);

        if (_timeProvider.GetElapsedTime(lastSweep) < _sweepInterval)
            return;

        // Only one of the concurrent callers sweeps.
        if (Interlocked.CompareExchange(ref _lastSweep, _timeProvider.GetTimestamp(), lastSweep) != lastSweep)
            return;

        foreach (var pair in _entries)
            if (IsExpired(pair.Value))
                _entries.TryRemove(pair);
    }
}
