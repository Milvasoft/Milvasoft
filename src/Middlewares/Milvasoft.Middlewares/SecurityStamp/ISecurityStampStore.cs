namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// Current security stamps of the users, read from <see cref="ISecurityStampSource"/> and cached for <see cref="SecurityStampOptions.CacheDuration"/>.
/// </summary>
public interface ISecurityStampStore
{
    /// <summary>
    /// Returns the current stamp of the user.
    /// </summary>
    /// <param name="userId">Id of the user, the text of the user id claim.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The stamp, or null when the source has none for the user.</returns>
    Task<string> GetAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drops the cached stamp of the user, so that the next request reads it from the source. Call it after the change of the stamp is
    /// committed. A stamp that is being read during the call is not put in the cache.
    /// </summary>
    /// <param name="userId">Id of the user, the text of the user id claim.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns></returns>
    Task InvalidateAsync(string userId, CancellationToken cancellationToken = default);
}
