# Milvasoft.Components.OpenApi

Transformers for `Microsoft.AspNetCore.OpenApi` documents.

**Use** for controller APIs documented with `AddOpenApi`.
**Do not use** it with Swashbuckle (that is `Milvasoft.Components.Swagger`). It does not render a UI.

## Registration

```csharp
using Milvasoft.Components.OpenApi;
using Milvasoft.Components.OpenApi.Attributes;
using Milvasoft.Components.Rest.MilvaResponse;

services.AddXmlComponentsForOpenApi(typeof(Program).Assembly);   // needs GenerateDocumentationFile
services.AddOpenApi("v1", options => options.AddMilvaTransformers());

app.MapOpenApi();
```

## What `AddMilvaTransformers()` adds

- Servers rewritten to `https://` and `http://` of the request host.
- Bearer security scheme, when an authentication scheme named `Bearer` is registered.
- Summaries and descriptions from XML comments.
- On controller actions: optional `Accept-Language` (default `tr-TR`) and `M-Metadata` headers; a `version` parameter is removed.
- Enum schemas, nullable enums included: names in the description and, for integer schemas, `x-enum-varnames`.
- Endpoints marked `[OpenApiExclude]` (`Milvasoft.Components.OpenApi.Attributes`) are left out.

The individual transformers are public in `.DocumentTransformers`, `.OperationTransformers` and `.SchemaTransformers` if you only need some.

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
- The header defaults cannot be configured; add your own transformer to override them.
- Controllers whose name starts with `Weather` get no extra headers.
- Without a generated XML file next to the assembly the summaries are simply missing.
