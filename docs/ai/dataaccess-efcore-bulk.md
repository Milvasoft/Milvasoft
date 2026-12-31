# Milvasoft.DataAccess.EfCore.Bulk

Bulk insert, update and delete on top of [dataaccess-efcore.md](dataaccess-efcore.md), using `Milvasoft.BulkExtensions.PostgreSql` (PostgreSQL only).

**Use** when writing hundreds of rows or more. No `IContextRepository` setup is shown here; add `AddInjectedDbContext<AppBulkDbContext>()` if you need it.
**Do not use** it with other database providers, or for a handful of rows.

## Registration

Derive the context from `MilvaBulkDbContext`, the repository from `BulkBaseRepository<TEntity, TContext>`, and enable the provider:

```csharp
using Milvasoft.BulkExtensions.PostgreSql;
using Milvasoft.Core.EntityBases.Abstract;
using Milvasoft.DataAccess.EfCore;
using Milvasoft.DataAccess.EfCore.Configuration;
using Milvasoft.DataAccess.EfCore.Bulk.DbContextBase;
using Milvasoft.Helpers.DataAccess.EfCore.Concrete;

public class AppBulkDbContext(DbContextOptions<AppBulkDbContext> options, IDataAccessConfiguration configuration, IServiceProvider serviceProvider)
    : MilvaBulkDbContext(options, configuration, serviceProvider)
{
    public DbSet<Product> Products { get; set; }
}

public class AppBulkRepository<TEntity>(AppBulkDbContext dbContext) : BulkBaseRepository<TEntity, AppBulkDbContext>(dbContext)
    where TEntity : class, IMilvaEntity;

services.ConfigureMilvaDataAccess();
services.AddDbContext<AppBulkDbContext>(o => o.UseNpgsql(connectionString, npgsql => npgsql.UseBulkExtensions()));
services.AddScoped(typeof(AppBulkRepository<>));
```

Namespaces: `Milvasoft.DataAccess.EfCore.Bulk.DbContextBase`, `Milvasoft.BulkExtensions`, `Milvasoft.BulkExtensions.PostgreSql`.
`BulkBaseRepository` is in `Milvasoft.Helpers.DataAccess.EfCore.Concrete`.
The other registration options are the same as for `MilvaDbContext`.

## Types

Repository (all of `IBaseRepository<TEntity>` plus):

- `BulkAddAsync(List<TEntity> entities, Action<BulkConfig> bulkConfig = null, CancellationToken cancellationToken = default)`
- `BulkUpdateAsync(...)`, `BulkDeleteAsync(...)`: same parameters.
- `BulkAddWithSaveChangesAsync(List<TEntity> entities, BulkConfig bulkConfig = null, ...)`, also `BulkUpdate...`, `BulkDelete...`: go through the change tracker, so related entities are saved too.
- `SaveChangesBulkAsync(BulkConfig bulkConfig = null)`

Context: `SaveChangesBulkAsync`. Direct `DbContext` extensions (`DbContextBulkExtensions`): `BulkInsertAsync`, `BulkUpdateAsync`, `BulkDeleteAsync`, `BulkInsertOrUpdateAsync`, `BulkReadAsync`, `TruncateAsync`, `BulkSaveChangesAsync`.

`BulkConfig`: `SetOutputIdentity`, `PropertiesToInclude`, `PropertiesToExclude`, `UpdateByProperties`, `CommandTimeout`.

## Example

```csharp
public static Task Import(AppBulkRepository<Product> products, List<Product> rows, CancellationToken cancellationToken)
    => products.BulkAddAsync(rows, config => config.SetOutputIdentity = true, cancellationToken);
```

## Pitfalls

- `UseBulkExtensions()` is optional (the provider is detected from EF Core); it makes the dependency visible.
- `BulkUpdateAsync` writes every mapped column, including empty creation audit fields of half-filled entities. Pass loaded entities or set `PropertiesToInclude`.
- Repository bulk methods apply auditing. The raw `DbContext` extensions (`dbContext.BulkInsertAsync`) do not.
- `BulkDeleteAsync` follows the soft deletion state, which is `Passive` (hard delete) by default.
- Repository bulk methods run immediately, also when the save choice is `Manual`; only the `...WithSaveChangesAsync` ones respect it.
- Generated identity values are written back only with `SetOutputIdentity = true`.

See [the BulkExtensions readme](../../src/BulkExtensions/README.md) for details.
