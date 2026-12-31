# Milvasoft.Interception.Ef

`[Transaction]` and `[WithNoLock]` on top of [interception.md](interception.md).

**Use** to run a whole handler or service method in one EF Core transaction.
**Do not use** it for calls that reach external systems you cannot roll back, or `[WithNoLock]` for data that must be consistent.

## Registration

Register the concrete `DbContext`, then:

```csharp
using Milvasoft.Interception.Decorator;
using Milvasoft.Interception.Ef;
using Milvasoft.Core.Abstractions;
using Milvasoft.Interception.Ef.Transaction;
using Milvasoft.Components.Rest.MilvaResponse;

services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
services.AddScoped<IOrderService, OrderService>();

services.AddMilvaInterception(typeof(OrderService).Assembly)
        .WithTransactionInterceptor(options =>
        {
            options.DbContextType = typeof(AppDbContext);
            options.RollbackOnUnsuccessfulResponse = true;
        });
```

`.WithNoLockInterceptor(options => options.DbContextType = typeof(AppDbContext))` enables `[WithNoLock]`.
With the parameterless, configuration bound forms use `PostConfigureTransactionInterceptionOptions(o => o.DbContextType = ...)`
or `PostConfigureNoLockInterceptionOptions(...)`.

## Types

- `TransactionAttribute(bool getDbContextFromServiceProvider = true)` in `Milvasoft.Interception.Ef.Transaction`.
- `WithNoLockAttribute(bool getDbContextFromServiceProvider = true)` in `Milvasoft.Interception.Ef.WithNoLock`.
- `ICanRetrieveDbContext.GetDbContext(Type contextType)`: implement it and pass `false` when the context is not the one in DI.

## Example

```csharp
public interface IOrderService : IInterceptable
{
    Task<Response> PlaceAsync(int productId);
}

public class OrderService(AppDbContext dbContext) : IOrderService
{
    [Transaction]
    public async Task<Response> PlaceAsync(int productId)
    {
        await dbContext.SaveChangesAsync();
        return Response.Success();
    }
}
```

## Pitfalls

- `DbContextType` is required; without it the first call throws `MilvaDeveloperException`. It must be resolvable from DI by that exact type.
- A returned `Response` with `IsSuccess = false` is **committed** unless `RollbackOnUnsuccessfulResponse` is true (default false). Exceptions always roll back.
- A transaction already open on the context is joined, not nested.
- The body may run again when the execution strategy retries (`EnableRetryOnFailure`).
- `[WithNoLock]` asks for read uncommitted; PostgreSQL treats it as read committed.
