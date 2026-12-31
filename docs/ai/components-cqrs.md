# Milvasoft.Components.CQRS

MediatR request and handler interfaces that return the Milvasoft response envelope.

**Use** for commands and queries in applications that use MediatR.
**Do not use** it expecting pipeline behaviours, validation or registration helpers: it only contains interfaces.

## Registration

Register MediatR yourself. The package pins `MediatR` to `12.5.0`.

```csharp
using Milvasoft.Components.CQRS.Command;
using Milvasoft.Components.CQRS.Query;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Components.Rest.Request;

services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(Program).Assembly));
```

## Types

| Request | Handler | Handler returns |
|---|---|---|
| `ICommand` | `ICommandHandler<TCommand>` | `Response` |
| `ICommand<T>` | `ICommandHandler<TCommand, T>` | `Response<T>` |
| `IQuery` | `IQueryHandler<TQuery>` | `Response` |
| `IQuery<T>` | `IQueryHandler<TQuery, T>` | `Response<T>` |
| `IListRequestQuery<T>` | `IListQueryHandler<TQuery, T>` | `ListResponse<T>` |

`IListRequestQuery<T>` also implements `IListRequest` (`PageNumber`, `RowCount`, `Filtering`, `Sorting`, `Aggregation`), so implement those properties.

## Example

```csharp
public record CreateProductCommand(string Name) : ICommand<int>;

public class CreateProductCommandHandler : ICommandHandler<CreateProductCommand, int>
{
    public Task<Response<int>> Handle(CreateProductCommand request, CancellationToken cancellationToken)
        => Task.FromResult(Response<int>.Success(1));
}

public record GetProductListQuery : ListRequest, IListRequestQuery<string>;

public class GetProductListQueryHandler : IListQueryHandler<GetProductListQuery, string>
{
    public Task<ListResponse<string>> Handle(GetProductListQuery request, CancellationToken cancellationToken)
        => Task.FromResult(ListResponse<string>.Success(["pen"]));
}
```

Deriving from the `ListRequest` record is the shortest way to satisfy `IListRequest`.

## Pitfalls

- Validation is not included. Use [Components.CQRS.Validation](components-cqrs-validation.md) to validate requests with FluentValidation.
- Do not upgrade MediatR past `12.5.0` in projects using this package.
