# Milvasoft.Components.OpenApi

Transformers for `Microsoft.AspNetCore.OpenApi` documents.

**Use** for controller APIs documented with `AddOpenApi`.
**Do not use** it with Swashbuckle (that is `Milvasoft.Components.Swagger`). It does not render a UI.

## Registration

```csharp
using Milvasoft.Components.OpenApi;
using Milvasoft.Components.OpenApi.Attributes;
using Milvasoft.Components.Rest.MilvaResponse;
using Microsoft.OpenApi;

services.AddXmlComponentsForOpenApi(typeof(Program).Assembly);   // needs GenerateDocumentationFile
services.AddOpenApi("v1", options => options.AddMilvaTransformers()
                                            .AddMilvaListRequestExamples()
                                            .AddMilvaApiInfo(new OpenApiInfo { Title = "Products API", Version = "1.0" }));

app.MapOpenApi();
```

- `AddMilvaListRequestExamples(ListRequest example = null)`: example for `ListRequest` and derived types, written with the JSON options of the API. The default example uses the `Id` property.
- `AddMilvaApiInfo(OpenApiInfo info)`: replaces the document info; an empty title or version keeps the generated one.
- `AddMilvaTransformers(headers => { headers.DefaultLanguage = "en-US"; headers.ExcludedControllerNamePrefixes = ["Health"]; })` changes the request header defaults.

## What `AddMilvaTransformers()` adds

- Servers rewritten to `https://` and `http://` of the request host.
- Bearer security scheme, when an authentication scheme named `Bearer` is registered.
- Summaries and descriptions from XML comments.
- On controller actions: optional `Accept-Language` (default `tr-TR`) and `M-Metadata` headers; a `version` parameter is removed.
- Enum schemas, nullable enums included: names in the description and, for integer schemas, `x-enum-varnames`.
- Endpoints marked `[OpenApiExclude]` (`Milvasoft.Components.OpenApi.Attributes`) are left out.

The individual transformers are public in `.DocumentTransformers`, `.OperationTransformers` and `.SchemaTransformers` if you only need some.

## Enum values as texts

`NullableEnumSchemaTransformer` is not added by default. It gives enum and nullable enum schemas without values a list like `"1 -> Active"`. To get the document of the project template, add it after the others:

```csharp
using Milvasoft.Components.OpenApi.SchemaTransformers;

services.AddOpenApi("v1", options =>
{
    options.AddMilvaTransformers();
    options.AddSchemaTransformer<NullableEnumSchemaTransformer>();
});
```

The schema says string then, while the API still reads and writes numbers. Leave it out when clients are generated from the document and send the values as they are typed.

## Example

```csharp
[ApiController]
[Route("products")]
public class ProductsController : ControllerBase
{
    /// <summary>Lists product names.</summary>
    [HttpGet]
    public Response<string> Get() => Response<string>.Success("pen");

    [HttpGet("internal")]
    [OpenApiExclude]
    public Response<string> Internal() => Response<string>.Success("secret");
}
```

## Pitfalls

- `[OpenApiExclude]` only hides the endpoint from the document. It stays callable; protect it with authorization.
- Controllers whose name starts with `Weather` get no extra headers, unless you change `ExcludedControllerNamePrefixes`.
- `AddMilvaListRequestExamples` does not replace an example a schema already has, and leaves out properties that derived types add.
- Without a generated XML file next to the assembly the summaries are simply missing.
