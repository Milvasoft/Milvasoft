using Milvasoft.Core.Exceptions;

namespace Milvasoft.Identity.Accessor;

/// <summary>
/// The user of the current operation. Without an authenticated user every member is null, empty or false.
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// Whether there is an authenticated user.
    /// </summary>
    bool IsAuthenticated { get; }

    /// <summary>
    /// Id of the user, or null.
    /// </summary>
    string UserId { get; }

    /// <summary>
    /// Name of the user, or null.
    /// </summary>
    string UserName { get; }

    /// <summary>
    /// Roles of the user.
    /// </summary>
    IReadOnlyCollection<string> Roles { get; }

    /// <summary>
    /// Address of the client, also for anonymous requests, or null.
    /// </summary>
    string IpAddress { get; }

    /// <summary>
    /// Returns the value of the first claim of the authenticated user with the type.
    /// </summary>
    /// <param name="claimType">Type of the claim.</param>
    /// <returns>The value, or null.</returns>
    string FindClaimValue(string claimType);

    /// <summary>
    /// Parses <see cref="UserId"/>.
    /// </summary>
    /// <typeparam name="TKey">Type of the id.</typeparam>
    /// <param name="userId">The id, default when the method returns false.</param>
    /// <returns>False when there is no authenticated user or the id cannot be parsed.</returns>
    bool TryGetUserId<TKey>(out TKey userId) where TKey : IParsable<TKey>;

    /// <summary>
    /// Returns the parsed <see cref="UserId"/>.
    /// </summary>
    /// <typeparam name="TKey">Type of the id.</typeparam>
    /// <returns>The id.</returns>
    /// <exception cref="MilvaUserFriendlyException">
    /// With <see cref="MilvaException.NotLoggedInUser"/> when there is no authenticated user or the id cannot be parsed.
    /// </exception>
    TKey GetRequiredUserId<TKey>() where TKey : IParsable<TKey>;
}
