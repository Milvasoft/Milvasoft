# Milvasoft.MultiTenancy and Milvasoft.MultiTenancy.EfCore

Resolves the tenant of each request and isolates rows of one database by `TenantId`.

**Use** for single database, shared table multi tenancy.
**Do not use** `MilvaMultiTenancyDbContext` for database per tenant: it filters rows, it does not switch connection strings.

## Registration

```csharp
using Milvasoft.Core.EntityBases.MultiTenancy;
using Milvasoft.MultiTenancy.Extensions;
using Milvasoft.MultiTenancy.ResolutionStrategy;
using Milvasoft.MultiTenancy.EfCore;
using Milvasoft.Core.EntityBases.Concrete.Auditing;
using Milvasoft.MultiTenancy.Store;
using Milvasoft.DataAccess.EfCore;
using Milvasoft.DataAccess.EfCore.Utils.Enums;

services.ConfigureMilvaDataAccess(c => c.DbContext.DefaultSoftDeletionState = SoftDeletionState.Active);

services.AddMultiTenancy<AppTenant, TenantId>()
        .WithResolutionStrategy<HeaderResolutionStrategy>()
        .WithStore<AppTenantStore>(ServiceLifetime.Scoped);

services.AddPooledDbContextFactory<AppDbContext>(o => o.UseNpgsql(connectionString));
services.AddScoped<MilvaMultiTenancyDbContextFactory<AppDbContext>>();
services.AddScoped(sp => sp.GetRequiredService<MilvaMultiTenancyDbContextFactory<AppDbContext>>().CreateDbContext());

// after UseRouting
app.UseMultiTenantAuthentication();   // instead of UseAuthentication
app.UseMultiTenancy<AppTenant, TenantId>();
app.UseAuthorization();
```

## Types

```csharp
public class AppTenant : MilvaTenant;

public class Order : AuditableEntity<int>, IHasTenantId
{
    public TenantId TenantId { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : MilvaMultiTenancyDbContext(options)
{
    public DbSet<Order> Orders { get; set; }
}

public class AppTenantStore(IConfiguration configuration) : ITenantStore<AppTenant, TenantId>
{
    public Task<AppTenant> GetTenantAsync(TenantId identifier) => Task.FromResult<AppTenant>(null); // load by id
}
```

- `TenantId` is `tenancyname_branchNo`, for example `acme_1`. The name is lower cased. `TenantId.TryParse(string)`.
- `HeaderResolutionStrategy` reads the `X-Tenant` header. `HostResolutionStrategy` returns the host name and needs a `string` tenant id, which `ITenantStore` cannot use (`TKey` must be a struct).
- Current tenant: inject `ITenantContext<AppTenant, TenantId>` (`IsResolved`, `Tenant`, `TenantIdentifier`, `SetTenant(tenant)` for jobs) or `context.GetTenant<AppTenant, TenantId>()`.
- `WithResolutionOptions(o => ...)`: `TenantClaimType` (default `tenant_id`), `IsTenantOptional`, `OnRejected`.
- `[AllowWithoutTenant]` lets an endpoint run without a tenant.
- Rejections: 400 missing, 404 unknown, 403 when the authenticated user's `tenant_id` claim is absent or different.
- `CachedTenantStore<TTenant, TKey>` (`Milvasoft.MultiTenancy.Stores.Redis`) only reads Redis; fill it with `SetTenantAsync`. There is no database fallback.
- Namespaces: `ITenantContext` in `Milvasoft.MultiTenancy.Context`, `AllowWithoutTenant` in `.Attributes`, resolution options in `.Options`.

## Database behavior

- Queries on `IHasTenantId` entities return only the current tenant's rows, and nothing without a tenant.
- `SaveChanges` stamps `TenantId` on inserts and throws `TenantMismatchException` for another tenant's rows or a missing tenant.

## Pitfalls

- In your `OnModelCreating`, configure entities **before** `base.OnModelCreating`. A tenant entity known only after it has no `TenantId` mapping and model creation fails. Call `UseSoftDeleteQueryFilter()` after `base`.
- `MilvaTenant.TenancyName` follows `Id`: setting an id of another tenancy changes it, and a JSON round trip restores it. `CachedTenantStore` uses Newtonsoft.Json, which restores the name lower cased, as in `TenantId`.
- A tenant that derives directly from `MilvaBaseTenant<TKey>` gets `TenancyName` back with System.Text.Json only. For Newtonsoft.Json (`CachedTenantStore`), override the property and add `[JsonProperty]`.
- A later `HasQueryFilter` on a tenant entity replaces the tenant filter.
- `ExecuteUpdate`, `ExecuteDelete` and direct bulk calls skip `SaveChanges` checks. Do not set `TenantId` in them.
- Resolve the context through the factory. A context from plain `AddDbContext` has no tenant and no data access configuration.
- The claim check needs authentication to run before the tenant middleware.
