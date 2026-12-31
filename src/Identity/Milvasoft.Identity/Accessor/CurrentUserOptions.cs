using System.Security.Claims;

namespace Milvasoft.Identity.Accessor;

/// <summary>
/// Claim types <see cref="HttpContextCurrentUser"/> reads.
/// </summary>
public class CurrentUserOptions
{
    /// <summary>
    /// Claim type of the user id.
    /// </summary>
    public string UserIdClaimType { get; set; } = ClaimTypes.NameIdentifier;

    /// <summary>
    /// Claim type of the user name. When null, the name of the identity is used, <see cref="ClaimsIdentity.Name"/>.
    /// </summary>
    public string UserNameClaimType { get; set; }

    /// <summary>
    /// Claim type of the roles.
    /// </summary>
    public string RoleClaimType { get; set; } = ClaimTypes.Role;

    /// <summary>
    /// Localizer key of the error thrown when a user is required and there is none.
    /// </summary>
    public string UnauthorizedMessageKey { get; set; } = "Unauthorized";
}
