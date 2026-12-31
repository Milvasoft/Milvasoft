using Milvasoft.Middlewares.SecurityStamp;
using System.Collections.Concurrent;

namespace Milvasoft.UnitTests.MiddlewareTests.Fixtures;

/// <summary>
/// Stamps by user id. <see cref="AfterRead"/> runs between the reading of a stamp and its return, with the number of the call.
/// </summary>
public class TestSecurityStampSource : ISecurityStampSource
{
    private int _callCount;

    public ConcurrentDictionary<string, string> Stamps { get; } = new();
    public Func<int, Task> AfterRead { get; set; } = _ => Task.CompletedTask;
    public int CallCount => _callCount;

    public async Task<string> GetSecurityStampAsync(string userId, CancellationToken cancellationToken = default)
    {
        var call = Interlocked.Increment(ref _callCount);
        var stamp = Stamps.GetValueOrDefault(userId);

        await AfterRead(call);

        return stamp;
    }
}
