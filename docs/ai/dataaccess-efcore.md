# Milvasoft.DataAccess.EfCore

Repositories, auditing, soft delete and list requests for EF Core.

**Use** for CRUD, paged lists, auditing and soft delete, instead of writing a generic repository.
**Do not use** it for complex reporting queries; query the `DbContext` directly. Bulk operations: [dataaccess-efcore-bulk.md](dataaccess-efcore-bulk.md).

## Registration

The context must receive `IDataAccessConfiguration`; repositories read it from the context.

```csharp
using Milvasoft.Core.EntityBases.Abstract;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Components.Rest.Request;
using Milvasoft.DataAccess.EfCore;
using Milvasoft.DataAccess.EfCore.Configuration;
using Milvasoft.DataAccess.EfCore.DbContextBase;
using Milvasoft.DataAccess.EfCore.Utils;
using Milvasoft.DataAccess.EfCore.Utils.Enums;
using Milvasoft.Helpers.DataAccess.EfCore.Concrete;

public class AppDbContext(DbContextOptions<AppDbContext> options, IDataAccessConfiguration configuration, IServiceProvider serviceProvider)
    : MilvaDbContext(options, configuration, serviceProvider)
{
    public DbSet<Product> Products { get; set; }
}

public class AppRepository<TEntity>(AppDbContext dbContext) : BaseRepository<TEntity, AppDbContext>(dbContext)
    where TEntity : class, IMilvaEntity;

services.ConfigureMilvaDataAccess(config =>
{
    config.DbContext.DefaultSoftDeletionState = SoftDeletionState.Active;
    config.DbContext.GetCurrentUserNameMethod = sp => sp.GetService<IHttpContextAccessor>()?.HttpContext?.User.Identity?.Name;
    config.Auditing.AuditCreator = true;
});
services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
services.AddInjectedDbContext<AppDbContext>();   // IContextRepository (transactions), IMilvaDbContextBase
services.AddScoped(typeof(AppRepository<>));
```

Namespaces: `Milvasoft.DataAccess.EfCore`, `.Configuration`, `.DbContextBase`, `.Utils`, `.Utils.Enums`, `.RepositoryBase.Abstract`.
`BaseRepository` is in `Milvasoft.Helpers.DataAccess.EfCore.Concrete`.

`ConfigureMilvaDataAccess(builder.Configuration)` binds `Milvasoft:DataAccess` instead. The section must exist (`MilvaDeveloperException` otherwise).
Only after that overload, `PostConfigureMilvaDataAccess(c => c.GetCurrentUserNameMethod = ...)` works.

## Repository methods (`IBaseRepository<TEntity>`)

All take a `CancellationToken`; reads take `tracking = false`, `splitQuery = false`. Sync versions exist.

- `GetByIdAsync(object id, conditionExpression)`, `GetFirstOrDefaultAsync(condition)`, `GetSingleOrDefaultAsync(condition)`, `GetSomeAsync(int count, conditionExpression)`
- Projection overloads: `...Async<TResult>(..., condition, projection, conditionAfterProjection)`
- `GetAllAsync(condition)` returns `List<TEntity>`
- `GetAllAsync(ListRequest listRequest, condition)` returns `ListResponse<TEntity>`; `CursorListRequest` returns `CursorListResponse<TEntity>`
- `GetForDeleteAsync(object id, includes)` loads an entity with the navigations to delete
- `AddAsync`, `AddRangeAsync`, `UpdateAsync(entity)`, `UpdateAsync(entity, cancellationToken, p => p.Name)`, `DeleteAsync`
- `ExecuteUpdateAsync(id | predicate, SetPropertyBuilder<TEntity>)`, `ExecuteDeleteAsync(id | predicate)`, `RestoreAsync(id | predicate)`
- `ChangeSaveChangesChoice(SaveChangesChoice.Manual)` then `SaveChangesAsync()`
- `ChangeSoftDeletionState(state)`, `FetchSoftDeletedEntities(true)`

`IContextRepository.ApplyTransactionAsync(Func<Task> function)` runs work in a transaction with the execution strategy.

Query extensions (`MilvaEfExtensions`): `WithFiltering`, `WithSorting`, `ToListResponseAsync(listRequest)`, `IncludeAll(dbContext)`, `IncludeTranslations(dbContext)`.

Model builder (call in `OnModelCreating` after `base`): `UseSoftDeleteQueryFilter()`, `UseTranslationEntityRelations()`, `UsePrecision(18, 10)`, `UseAnnotationPrecision()`, `UseIndexToSoftDeletableEntities()`, `UseIndexToCreationAuditableEntities()`, `UseTurkishCollation()`.

## Example

```csharp
public static async Task<ListResponse<string>> Names(AppRepository<Product> products, ListRequest request, CancellationToken cancellationToken)
    => await products.GetAllAsync<string>(request, projection: p => p.Name, cancellationToken: cancellationToken);

public static Task<int> Rename(AppRepository<Product> products, int id, string name, CancellationToken cancellationToken)
    => products.ExecuteUpdateAsync(id, new SetPropertyBuilder<Product>().SetPropertyValue(p => p.Name, name), cancellationToken);
```

## Pitfalls

- **Deletes are hard deletes by default.** `DefaultSoftDeletionState` is `Passive`, even for entities with `IsDeleted`. Set `Active` for soft delete.
- With `ResetSoftDeleteStateAfterEveryOperation` (default true), `ChangeSoftDeletionState` applies to the next operation only.
- `AuditCreator`, `AuditModifier`, `AuditDeleter` are off by default and need `GetCurrentUserNameMethod`.
- Times are UTC by default (`UseUtcForDateTime`).
- `ListRequest` filtering needs `[Filterable(true)]`, see [components-rest.md](components-rest.md).
- `IMilvaDbContextBase` is the `AppDbContext` of the scope when that is registered as scoped (also with a pool or a factory). With a singleton or transient context it is a separate instance per scope.
- Every repository write saves immediately unless the save choice is `Manual`.
