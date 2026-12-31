using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Milvasoft.Components.OpenApi.SchemaTransformers;

/// <summary>
/// Gives the schema of an enum or nullable enum without values a list of texts in the form "1 -> Active". Schemas that already have values are
/// not changed. Not part of <c>AddMilvaTransformers</c>, add it after that when clients depend on this list.
/// </summary>
/// <remarks>
/// The schema becomes a string schema, although the API still reads and writes numbers. Clients that are generated from the document or validate
/// with it get the texts and not the values. <see cref="EnumSchemaTransformer"/> documents the names without this difference.
/// </remarks>
public class NullableEnumSchemaTransformer : IOpenApiSchemaTransformer
{
    /// <inheritdoc/>
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;

        type = Nullable.GetUnderlyingType(type) ?? type;

        if (!type.IsEnum || schema.Enum is { Count: > 0 })
            return Task.CompletedTask;

        var names = Enum.GetNames(type);
        var values = Enum.GetValuesAsUnderlyingType(type);

        schema.Type = JsonSchemaType.String;
        schema.Format = null;
        schema.Enum = [.. names.Select((name, index) => (JsonNode)$"{Convert.ToString(values.GetValue(index), CultureInfo.InvariantCulture)} -> {name}")];

        return Task.CompletedTask;
    }
}
