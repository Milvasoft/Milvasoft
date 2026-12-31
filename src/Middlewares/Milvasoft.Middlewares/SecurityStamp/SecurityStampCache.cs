using Milvasoft.Middlewares.Internal;

namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// Stamps in the memory of the process. A stamp is only added when its user was not invalidated since the reading of the stamp began.
/// </summary>
/// <param name="timeProvider">Source of the time.</param>
internal sealed class SecurityStampCache(TimeProvider timeProvider)
{
    // Users share the versions, so their number does not grow. A collision only prevents that a stamp is cached once.
    private const int _versionCount = 1024;

    private readonly ExpiringDictionary<string> _stamps = new(timeProvider);
    private readonly UserVersion[] _versions = [.. Enumerable.Range(0, _versionCount).Select(_ => new UserVersion())];

    private sealed class UserVersion
    {
        public Lock Lock { get; } = new();
        public long Value { get; set; }
    }

    internal string Get(string userId) => _stamps.Get(userId);

    /// <summary>
    /// Returns the version to pass to <see cref="TryAdd"/>. Call it before the stamp is read from the source.
    /// </summary>
    internal long GetVersion(string userId)
    {
        var version = FindVersion(userId);

        lock (version.Lock)
            return version.Value;
    }

    /// <summary>
    /// Adds the stamp, unless the user was invalidated after <paramref name="version"/> was read.
    /// </summary>
    internal bool TryAdd(string userId, string stamp, long version, TimeSpan duration)
    {
        var current = FindVersion(userId);

        lock (current.Lock)
        {
            if (current.Value != version)
                return false;

            _stamps.Set(userId, stamp, duration);

            return true;
        }
    }

    internal void Invalidate(string userId)
    {
        var version = FindVersion(userId);

        lock (version.Lock)
        {
            version.Value++;
            _stamps.Remove(userId);
        }
    }

    private UserVersion FindVersion(string userId) => _versions[(uint)userId.GetHashCode() % _versionCount];
}
