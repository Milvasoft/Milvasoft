using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Components.Rest.Request;
using System.Text.Json;

namespace Milvasoft.Components.OpenApi.SchemaTransformers;

/// <summary>
/// Adds an example with paging, filtering, sorting and aggregation to the schemas of <see cref="ListRequest"/> and the types derived from it.
/// </summary>
/// <remarks>
/// The example is serialized with the JSON options of the API, so property names and enum values look as the API expects them.
/// A schema that already has an example is not changed. Properties that a derived type adds are not in the example.
/// </remarks>
/// <param name="example">Example to show. Null uses an example on the <c>Id</c> property.</param>
public class ExampleSchemaTransformer(ListRequest example) : IOpenApiSchemaTransformer
{
    private const string _defaultPropertyName = "Id";

    private readonly ListRequest _example = example ?? CreateDefaultExample();

    /// <summary>
    /// Creates the transformer with the default example.
    /// </summary>
    [ActivatorUtilitiesConstructor]
    public ExampleSchemaTransformer() : this(null)
    {
    }

    /// <inheritdoc/>
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
#pragma warning disable CS0618 // Example is obsolete in favor of Examples, but OpenAPI 3.0 documents only have the single example.
        if (schema.Example != null || !context.JsonTypeInfo.Type.IsAssignableTo(typeof(ListRequest)))
            return Task.CompletedTask;

        // The type information is missing only when the API uses source generated JSON without ListRequest.
        if (context.JsonTypeInfo.Options.TryGetTypeInfo(typeof(ListRequest), out var typeInfo))
            schema.Example = JsonSerializer.SerializeToNode(_example, typeInfo);
#pragma warning restore CS0618

        return Task.CompletedTask;
    }

    private static ListRequest CreateDefaultExample() => new()
    {
        PageNumber = 1,
        RowCount = 10,
        Filtering = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = _defaultPropertyName, Value = 1, Type = FilterType.EqualTo }] },
        Sorting = new SortRequest { SortBy = _defaultPropertyName, Type = SortType.Asc },
        Aggregation = new AggregationRequest { Criterias = [new AggregationCriteria { AggregateBy = _defaultPropertyName, Type = AggregationType.Max }] }
    };
}
