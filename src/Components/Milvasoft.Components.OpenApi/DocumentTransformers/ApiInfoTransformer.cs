using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Milvasoft.Components.OpenApi.DocumentTransformers;

/// <summary>
/// Sets the API information (title, version, description, contact, license) of the document.
/// </summary>
/// <param name="info">API information. The generated title and version are kept when they are empty here, because a document must have both.</param>
public class ApiInfoTransformer(OpenApiInfo info) : IOpenApiDocumentTransformer
{
    private readonly OpenApiInfo _info = info ?? throw new ArgumentNullException(nameof(info));

    /// <inheritdoc/>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        // A copy, so that a later transformer that edits the document does not change the configured instance.
        var documentInfo = new OpenApiInfo(_info);

        if (string.IsNullOrWhiteSpace(documentInfo.Title))
            documentInfo.Title = document.Info?.Title;

        if (string.IsNullOrWhiteSpace(documentInfo.Version))
            documentInfo.Version = document.Info?.Version;

        document.Info = documentInfo;

        return Task.CompletedTask;
    }
}
