# Milvasoft.Components.Excel

Exports lists and `ListResponse<T>` to xlsx with ClosedXML.

**Use** for "download as Excel" of a list.
**Do not use** it for reading files, or for very large exports: the workbook is built in memory.

## Registration

```csharp
using Milvasoft.Components.Excel;

services.AddMilvaExcelExporter(o => o.MaxRowCount = 50_000);   // IExcelExporter, scoped
```

Without DI: `new ExcelExporter(localizer)`.

## Example

```csharp
public async Task<IResult> ExportProducts(IMediator mediator, IExcelExporter exporter)
{
    ListResponse<ProductListDto> response = await mediator.Send(new GetProductListQuery());

    var stream = exporter.Export(response);

    return Results.File(stream, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "products.xlsx");
}
```

With chosen columns:

```csharp
var stream = exporter.Export(products,
[
    new ExcelColumn<Product>("Name", p => p.Name),
    new ExcelColumn<Product>("Price", p => p.Price, "#,##0.00"),
]);
```

`ExportTo(destinationStream, items)` writes into your stream, for example a file.

## Columns

- From `columns` when you pass them.
- From `response.Metadatas` when a list response has metadata ([interception.md](interception.md)): only `Display` columns, `LocalizedName` as header, `DisplayFormat` (`"{Amount} {Currency}"`, paths from the row, not applied to decimals) and `DefaultValue` for missing values.
- Otherwise the public properties of the row type, except `ExcludedProperties` and properties with `[Browsable(false)]`, `[ExcludeFromMetadata]`, `[HideByRole]`, `[Mask]` or `[MaskByRole]`.

## Cells

- Numbers, dates and times stay typed. `DateTimeOffset` is written in UTC.
- Enums are localized with the key `{EnumType}.{Value}`, booleans with `YesKey`/`NoKey`.
- Lists are joined with `, `. Other objects show their `Name`, otherwise the cell is empty.
- Texts are written as texts, never as formulas. Texts starting with `=`, `+`, `-`, `@`, tab, carriage return or `'` also get the quote prefix, so editing the cell does not turn them into formulas.
- Texts longer than 32,767 characters are cut.

## Options

| `ExcelExportOptions` | Default |
|---|---|
| `SheetName` | `Sheet1` (made valid for Excel) |
| `MaxRowCount` | `100000`; a longer list throws `MilvaUserFriendlyException` with `RowLimitMessageKey` (`ExportRowLimitExceeded`, `{0}` is the limit) |
| `DateTimeFormat`, `DateFormat` | `yyyy-MM-dd HH:mm:ss`, `yyyy-MM-dd` |
| `YesKey`, `NoKey` | `Yes`, `No` |
| `ColumnWidthSampleSize` | `100` rows; `0` keeps the default widths |
| `ExcludedProperties` | empty; also applied to the columns of the metadata |
| `WriteValuesAsText` | `false`; `true` writes `ToString()` of every value in the current culture |

With `WriteValuesAsText` Excel cannot calculate with the cells or sort them as numbers and dates, enums and booleans are not localized, and objects show everything their `ToString()` returns (all members of a record).

### To get the behaviour of the project template

Text cells, no `Id` column, widths from all rows:

```csharp
services.AddMilvaExcelExporter();

// In the export service, after the metadata is generated and an empty list is answered with null. queryResponse is IHasMetadata.
var options = new ExcelExportOptions
{
    SheetName = fileName,
    WriteValuesAsText = true,
    ColumnWidthSampleSize = int.MaxValue,
};
options.ExcludedProperties.Add("Id");

// The template writes a default value only in columns with a display format.
foreach (var metadata in queryResponse.Metadatas.Where(m => string.IsNullOrWhiteSpace(m.DisplayFormat)))
    metadata.DefaultValue = null;

MemoryStream stream = exporter.Export((dynamic)queryResponse, options);   // dynamic: the row type is only known at run time
```

Row types must be public for the `dynamic` call.

## Pitfalls

- Options passed to a call replace the registered options, they are not merged.
- Limit the query too (`ListRequest.RowCount`): the exporter cannot stop the list from being loaded.
