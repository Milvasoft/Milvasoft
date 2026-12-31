# Milvasoft.Identity

User management primitives without ASP.NET Core Identity stores: password hashing, lockout, user tokens and JWT.

**Use** for login, registration, password reset and token creation.
**Do not use** it expecting persistence, sessions, refresh token storage or authentication middleware: managers only change the user object; you save it and you configure `AddJwtBearer`.

## Registration

```csharp
using Milvasoft.Identity.Builder;
using Milvasoft.Core;                  // AddMilvaDefaultLogger
using Milvasoft.Identity.Abstract;
using Milvasoft.Identity.Concrete.Entity;

services.AddMilvaDefaultLogger();                         // MilvaTokenManager needs an IMilvaLogger

var identity = services.AddMilvaIdentity<User, int>(configuration)
                       .WithOptions(options =>
                       {
                           options.Token.SymmetricPublicKey = signingKey;           // at least 32 bytes
                           options.Token.ExpirationMinute = 30;
                           options.Token.TokenValidationParameters = new TokenValidationParameters
                           {
                               ValidIssuer = "api",
                               ValidAudience = "app"
                           };
                       })
                       .WithDefaultUserManager()
                       .WithDefaultTokenManager();

authentication.AddJwtBearer(o => o.TokenValidationParameters = identity.IdentityOptions.Token.TokenValidationParameters);
```

`WithOptions()` without arguments binds `Milvasoft:Identity` (the section, including `Token:TokenValidationParameters`, must exist).
`WithUserManager<T>()`, `WithTokenManager<T>()` plug in your own.
`AddMilvaIdentity` also registers `Lazy<T>` injection, which `MilvaUserManager` needs. Calling `services.AddMilvaLazy()` too is harmless.
`AddJwtBearer` comes from `Microsoft.AspNetCore.Authentication.JwtBearer`, which this package does not reference.
Namespaces: `.Builder`, `.Abstract`, `.Concrete`, `.Concrete.Entity`, `.Concrete.Options`, `.TokenProvider`, `.TokenProvider.AuthToken`.

## Types

- `MilvaUser<TKey>`: base class of your user entity.
- `IMilvaUserManager<TUser, TKey>`:
  - `ConfigureForCreate(ref TUser user, string password)`
  - `bool CheckPassword(TUser user, string password, out bool rehashNeeded)`, `RehashPassword`
  - `ValidateAndSetPasswordHash`, `SetPasswordHash`, `string ValidatePassword(string password)` (null when valid)
  - `CheckPreLoginAndThrowIfInvalid(TUser user)`, `bool ConfigureLockout(TUser user, bool accessFailed)`
  - `string GenerateUserToken(TUser user, Purpose purpose, string value = null)`, `VerifyUserToken(user, purpose, token, value)`
  - `GenerateDigitToken`, `VerifyDigitToken` (need `Token.DigitTokenSecret` or a symmetric key)
  - `RotateSecurityStamp`, `SetEmail`, `ConfirmEmail`
- `Purpose`: `EmailConfirm`, `EmailChange`, `PasswordReset`.
- `IMilvaTokenManager`: `string GenerateToken(DateTime? expired = null, string issuer = null, params Claim[] claims)`, `ClaimsPrincipal GetClaimsPrincipalIfValid(string token)` (null if invalid).
- `IMilvaPasswordHasher`: `HashPassword`, `VerifyHashedPassword`.

## Current user

```csharp
using Milvasoft.Identity.Accessor;   // ICurrentUser, CurrentUserOptions
using Milvasoft.Identity.Builder;    // AddMilvaCurrentUser

services.AddMilvaCurrentUser(o => o.UserIdClaimType = "sub");   // scoped ICurrentUser, no other identity registration needed

var ownerId = currentUser.GetRequiredUserId<int>();
```

- `HttpContextCurrentUser` reads the claims of the authenticated identities of `HttpContext.User`; configure authentication yourself.
- Without a request or an authenticated user: `IsAuthenticated` is false, `UserId` and `UserName` are null, `Roles` is empty. `IpAddress` is the connection address also for anonymous requests; headers are not read.
- `GetRequiredUserId<TKey>()` throws `MilvaUserFriendlyException` (`UnauthorizedMessageKey`, `MilvaException.NotLoggedInUser`); the [exception handling middleware](middlewares.md) returns it as 401.
- Defaults: `UserIdClaimType` = `ClaimTypes.NameIdentifier`, `RoleClaimType` = `ClaimTypes.Role`, `UserNameClaimType` = null (`Identity.Name`). `JwtBearer` maps `sub` to `NameIdentifier` unless `MapInboundClaims` is false.

## Example

```csharp
public class User : MilvaUser<int>
{
}

public static string SignIn(IMilvaUserManager<User, int> users, IMilvaTokenManager tokens, User user, string password)
{
    users.CheckPreLoginAndThrowIfInvalid(user);

    var success = users.CheckPassword(user, password, out var rehashNeeded);

    users.ConfigureLockout(user, accessFailed: !success);

    if (!success)
        return null;

    if (rehashNeeded)
        users.RehashPassword(user, password);

    return tokens.GenerateToken(claims: [new Claim(ClaimTypes.Name, user.UserName)]);
}
// Save `user` afterwards, also when the sign in failed (lockout counters).
```

## Pitfalls

- `Token.TokenValidationParameters` is null by default: set it, or `WithOptions` throws `MilvaDeveloperException`. So does a missing `Milvasoft:Identity` section.
- `ConfigureForCreate` and the other manager methods do not save anything.
- Password defaults: 6 characters, digit, lower, upper and symbol required. Lockout: 5 attempts, 5 minutes.
- `Token.UseUtcForDateTimes` is false by default.
- `NormalizedUserName` and `NormalizedEmail` are computed from `UserName` and `Email`; assigning them has no effect.
- `ConfigureLockout` only counts for users with `LockoutEnabled` (set by `ConfigureForCreate` by default).
