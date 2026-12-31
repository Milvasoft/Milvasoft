using Milvasoft.Components.Rest.MilvaResponse;

namespace Milvasoft.Components.CQRS.Validation;

/// <summary>
/// Options of <see cref="ValidationBehaviorForResponse{TRequest, TResponse}"/>. Set them with <c>services.Configure&lt;ValidationBehaviorOptions&gt;(...)</c>.
/// </summary>
public class ValidationBehaviorOptions
{
    /// <summary>
    /// Leaves <see cref="ResponseMessage.Key"/> of the error messages empty instead of writing the path of the validated property to it.
    /// Default is false. When enabled, a client cannot tell which field a message belongs to, and equal messages of different fields are
    /// returned once.
    /// </summary>
    public bool LeaveMessageKeysEmpty { get; set; }

    /// <summary>
    /// Generates the metadata of failed responses that can carry it, such as <see cref="Response{T}"/> and <see cref="ListResponse{T}"/>.
    /// Default is null, failed responses have no metadata because they have no data. With Milvasoft.Interception:
    /// <c>(services, response) =&gt; new ResponseMetadataGenerator(services).GenerateMetadataAsync(response)</c>.
    /// </summary>
    public Func<IServiceProvider, IHasMetadata, Task> MetadataGenerator { get; set; }
}
