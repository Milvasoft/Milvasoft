using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Identity.Accessor;
using Milvasoft.MultiTenancy.Context;
using Milvasoft.MultiTenancy.Options;

namespace Milvasoft.Middlewares.Internal;

/// <summary>
/// Tenant of the current request.
/// </summary>
internal static class CallerTenant
{
    /// <summary>
    /// Returns the id of the tenant the tenant middleware resolved, otherwise the tenant claim of the user, otherwise null.
    /// </summary>
    internal static string GetId(HttpContext httpContext, ICurrentUser currentUser)
        => httpContext.RequestServices.GetService<ITenantContext>()?.TenantIdentifier?.ToString()
           ?? currentUser.FindClaimValue(httpContext.RequestServices.GetService<TenantResolutionOptions>()?.TenantClaimType ?? TenantResolutionOptions.DefaultTenantClaimType);
}
