namespace Milvasoft.Components.OpenApi.OperationTransformers;

/// <summary>
/// Options of <see cref="RequestHeaderTransformer"/>.
/// </summary>
public class RequestHeaderOptions
{
    /// <summary>
    /// Controllers whose name starts with one of these values are left as they are. The comparison ignores case. Default is <c>Weather</c>.
    /// </summary>
    public List<string> ExcludedControllerNamePrefixes { get; set; } = ["Weather"];

    /// <summary>
    /// Default value of the <c>Accept-Language</c> header, also shown as the example in its description. Default is <c>tr-TR</c>.
    /// Null or empty documents the header without a default value.
    /// </summary>
    public string DefaultLanguage { get; set; } = "tr-TR";
}
