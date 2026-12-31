using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Milvasoft.Components.OpenApi.OperationTransformers;

/// <summary>
/// Adds the "Accept-Language" and "M-Metadata" headers and removes the "version" parameter for controller actions.
/// The controllers in <see cref="RequestHeaderOptions.ExcludedControllerNamePrefixes"/> (by default "Weather") are skipped.
/// </summary>
/// <param name="options">Options. Null uses the defaults.</param>
public class RequestHeaderTransformer(RequestHeaderOptions options) : IOpenApiOperationTransformer
{
    private readonly RequestHeaderOptions _options = options ?? new RequestHeaderOptions();

    /// <summary>
    /// Creates the transformer with the default options.
    /// </summary>
    [ActivatorUtilitiesConstructor]
    public RequestHeaderTransformer() : this(null)
    {
    }

    /// <inheritdoc/>
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        // Ensure parameters list is initialized
        operation.Parameters ??= [];

        // Check if the action belongs to a controller
        if (context.Description.ActionDescriptor is ControllerActionDescriptor descriptor)
        {
            if (_options.ExcludedControllerNamePrefixes?.Exists(prefix => descriptor.ControllerName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) == true)
                return Task.CompletedTask;

            // 1. Remove "version" parameter if it exists
            var versionParameter = operation.Parameters.FirstOrDefault(p => p.Name == "version");

            if (versionParameter != null)
                operation.Parameters.Remove(versionParameter);

            // 2. Add "Accept-Language" header parameter
            // Check if it already exists to avoid duplicates
            if (!operation.Parameters.Any(p => p.Name == "Accept-Language" && p.In == ParameterLocation.Header))
            {
                var hasDefaultLanguage = !string.IsNullOrWhiteSpace(_options.DefaultLanguage);

                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = "Accept-Language",
                    In = ParameterLocation.Header,
                    Description = hasDefaultLanguage ? $"The lang iso code of system. (e.g. {_options.DefaultLanguage})" : "The lang iso code of system.",
                    Required = false,
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Default = hasDefaultLanguage ? _options.DefaultLanguage : null
                    }
                });
            }

            operation.Parameters.Add(new OpenApiParameter()
            {
                Name = "M-Metadata",
                In = ParameterLocation.Header,
                Description = "Generate metadatada. Can be true or false",
                Required = false,
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.Boolean,
                    Default = false
                }
            });
        }

        return Task.CompletedTask;
    }
}