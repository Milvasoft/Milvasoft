# Milvasoft.Components.Rest

Response envelope and list request models.

**Use** for every API or handler result and for list endpoints with paging, filtering, sorting and aggregation.
**Do not use** it expecting HTTP behaviour: nothing here sets the HTTP status code or catches exceptions. The application does that.

No registration is needed, except for the [formatters](#linked-property-formatters). Namespaces:

```csharp
using Milvasoft.Components.Rest;                // ToSuccessResponse, AddResponseConverters
using Milvasoft.Components.Rest.Enums;          // MessageType, FilterType, SortType, AggregationType
using Milvasoft.Components.Rest.MilvaResponse;  // Response, Response<T>, ListResponse<T>
using Milvasoft.Components.Rest.Request;        // ListRequest, FilterRequest, RequestQueryOptions
using Milvasoft.Attributes.Annotations;
```

## Types

- `Response`: `IsSuccess`, `StatusCode`, `List<ResponseMessage> Messages`.
  - `Response.Success()`, `Success(string)`, `Success(string, MessageType)`, `Success(ResponseMessage)`
  - `Response.Error()`, `Error(string)`, `Error(string, MessageType)`, `Error(ResponseMessage)` (status 400)
  - `AddMessage(string key, string message, MessageType messageType)`, `ThrowExceptionIfFail()`
- `Response<T> : Response`: `T Data`, `bool IsCachedData`, `Metadatas`.
  - `Response<T>.Success(T data)`, `Success(T data, string message)`, `Error(T data, string message)`
- `ListResponse<T> : Response<List<T>>`: `CurrentPageNumber`, `TotalPageCount`, `TotalDataCount`, `AggregationResults`.
  - `ListResponse<T>.Success(List<T> data)`, `Success(List<T> data, int? currentPage, int? totalPageCount, int? totalDataCount)`
  - `ListResponse<TReturn> Convert<TReturn>(List<TReturn> data)` keeps paging and messages.
- `CursorListResponse<T>`: `NextCursor`, `PrevCursor`, `HasNextPage`, `HasPreviousPage`.
- `ResponseMessage { Key, Message, Type }`. `MessageType`: `Information`, `Validation`, `Unauthorized`, `Forbidden`, `Warning`, `Error`, `Fatal`.
- Extensions: `data.ToSuccessResponse()`, `data.ToErrorResponse("key")`.
- `ListRequest`: `PageNumber`, `RowCount`, `Filtering`, `Sorting`, `Aggregation`.
- `CursorListRequest`: `Cursor`, `RowCount`, `Filtering`, `Sorting`, `Aggregation`, `PreCalculatedTotalCount`.
- `FilterRequest`: `Connector MergeType` (namespace `ExpressionBuilder.Common`), `List<FilterCriteria> Criterias`.
- `FilterCriteria`: `string FilterBy`, `object Value`, `object OtherValue`, `FilterType Type`.
- `SortRequest`: `string SortBy`, `SortType Type`. `AggregationCriteria`: `string AggregateBy`, `AggregationType Type`.

Run list requests against EF Core with `ToListResponseAsync` (see [dataaccess-efcore.md](dataaccess-efcore.md)).

## Example

```csharp
public class ProductDto
{
    public int Id { get; set; }

    [Filterable(true)]          // Milvasoft.Attributes.Annotations
    public string Name { get; set; }

    [Aggregatable(true)]
    public decimal Price { get; set; }
}

var request = new ListRequest
{
    PageNumber = 1,
    RowCount = 20,
    Filtering = new FilterRequest
    {
        Criterias = [new FilterCriteria { FilterBy = "Name", Type = FilterType.Contains, Value = "pen" }]
    },
    Sorting = new SortRequest { SortBy = "Id", Type = SortType.Desc }
};

static Response<ProductDto> Find(ProductDto product)
    => product is null
        ? Response<ProductDto>.Error(null, "ProductNotFound")
        : Response<ProductDto>.Success(product);
```

## Linked property formatters

`[LinkedWith]` fills a property from another one with a formatter. The response interceptor applies it ([interception.md](interception.md)). Two formatters are included, in `Milvasoft.Components.Rest.LinkedWithFormatters`:

- `EnumFormatter<TEnum>`: resource `{enum type name}.{value name}`, for example `OrderStatus.Shipped`. Without a resource it gives the value name.
- `YesNoFormatter`: resources `Yes` and `No`. Without a resource it gives the key itself.

```csharp
using Milvasoft.Attributes.Annotations;
using Milvasoft.Components.Rest.LinkedWithFormatters;

services.AddMilvaLinkedWithFormatters(typeof(OrderStatus).Assembly);
services.AddMilvaOptionsDataFetchers();

public class OrderDto
{
    public OrderStatus Status { get; set; }

    [LinkedWith<EnumFormatter<OrderStatus>>(nameof(Status), $"{EnumFormatter<OrderStatus>.FormatterName}.{nameof(OrderStatus)}")]
    public string StatusName { get; set; }

    public bool IsPaid { get; set; }

    [LinkedWith<YesNoFormatter>(nameof(IsPaid), YesNoFormatter.FormatterName)]
    public string IsPaidText { get; set; }
}
```

- `AddMilvaLinkedWithFormatters(params Assembly[] assemblies)`: registers `YesNoFormatter` and a formatter for every public enum of the assemblies, as keyed scoped services.
- `AddMilvaLinkedWithFormatters(Action<YesNoFormatterOptions> configureYesNo, params Assembly[] assemblies)`: also sets `YesKey` and `NoKey` (resource keys or plain texts).
- `AddMilvaOptionsDataFetchers()`: registers `EnumLocalizedValueFetcher` and `BoolLocalizedValueFetcher` for `[Options]`.
- `IMilvaLocalizer` is optional.

## Pitfalls

- The formatter key of an enum is its short name. When two enums share a name, only the first one is registered and the other gets its value names without translation.
- Formatter and fetcher keys that are already registered are kept, so register your own formatter for a key before these methods.
- **Filtering, sorting and aggregation are opt-in.** With the default `RequestQueryOptions.RequireExplicitOptIn = true`, only `Id` and properties marked `[Filterable(true)]` can be filtered or sorted, and only `Id` or `[Aggregatable(true)]` aggregated. Anything else throws `MilvaUserFriendlyException`.
- `RequestQueryOptions` is static and process wide: `MaxRowCount` (1000), `MaxCriteriaCount` (50), `MaxListItemCount` (1000).
- `RowCount` above `MaxRowCount` is silently capped.
- `Response.Error(...)` sets `StatusCode = 400` in the body only. Map it to the HTTP status yourself.
- The `string` passed to `Success`/`Error` is a message or a localizer key; it is translated only by the response interceptor ([interception.md](interception.md)).
- Nested filter paths are written `Parent.Child` or `Parent[Child]`.
- Date properties do not support `FilterType.EqualTo`; use `DateEqualTo`.
