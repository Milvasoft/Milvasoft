using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Milvasoft.Core.Exceptions;
using System.Globalization;
using System.Security.Claims;

namespace Milvasoft.Identity.Accessor;

/// <summary>
/// <see cref="ICurrentUser"/> of the current http request. It reads the claims the authentication middleware set on
/// <see cref="HttpContext.User"/>, only of authenticated identities. Request headers are not read.
/// </summary>
/// <param name="httpContextAccessor">Accessor of the current request.</param>
/// <param name="options">Claim types.</param>
public class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor, IOptions<CurrentUserOptions> options) : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor = httpContextAccessor;
    private readonly CurrentUserOptions _options = options.Value;

    /// <inheritdoc/>
    public bool IsAuthenticated => Identities.Any();

    /// <inheritdoc/>
    public string UserId => FindClaimValue(_options.UserIdClaimType);

    /// <inheritdoc/>
    public string UserName => _options.UserNameClaimType == null
        ? Identities.FirstOrDefault()?.Name
        : FindClaimValue(_options.UserNameClaimType);

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Roles
        => Identities.SelectMany(i => i.FindAll(_options.RoleClaimType)).Select(c => c.Value).Distinct().ToList();

    /// <inheritdoc/>
    public string IpAddress
    {
        get
        {
            var address = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;

            if (address == null)
                return null;

            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }
    }

    private IEnumerable<ClaimsIdentity> Identities
        => _httpContextAccessor.HttpContext?.User?.Identities.Where(i => i.IsAuthenticated) ?? [];

    /// <inheritdoc/>
    public string FindClaimValue(string claimType) => Identities.Select(i => i.FindFirst(claimType)).FirstOrDefault(c => c != null)?.Value;

    /// <inheritdoc/>
    public bool TryGetUserId<TKey>(out TKey userId) where TKey : IParsable<TKey>
    {
        var value = UserId;

        if (!string.IsNullOrWhiteSpace(value) && TKey.TryParse(value, CultureInfo.InvariantCulture, out userId))
            return true;

        userId = default;

        return false;
    }

    /// <inheritdoc/>
    public TKey GetRequiredUserId<TKey>() where TKey : IParsable<TKey>
        => TryGetUserId<TKey>(out var userId)
            ? userId
            : throw new MilvaUserFriendlyException(_options.UnauthorizedMessageKey, MilvaException.NotLoggedInUser);
}
