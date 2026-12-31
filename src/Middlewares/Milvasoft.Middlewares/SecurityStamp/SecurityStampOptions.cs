using Microsoft.AspNetCore.Http;

namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// Options of the security stamp validation.
/// </summary>
public class SecurityStampOptions
{
    /// <summary>
    /// Claim type of the stamp in the token. Default is "security_stamp".
    /// </summary>
    public string StampClaimType { get; set; } = "security_stamp";

    /// <summary>
    /// How long a stamp is cached. With the in-memory cache and more than one server this is also how long the other servers still accept a
    /// revoked token. <see cref="TimeSpan.Zero"/> reads the source for every request.
    /// </summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Rejects authenticated requests without a stamp claim. When it is off, tokens without the claim are accepted and cannot be revoked.
    /// </summary>
    public bool RejectMissingStamp { get; set; } = true;

    /// <summary>
    /// Returns true for authenticated requests that are not checked, for example those of an API key scheme with its own revocation. Decide
    /// with the authentication scheme or the endpoint, not with a value the client can choose.
    /// </summary>
    public Func<HttpContext, bool> IsExempt { get; set; }
}
