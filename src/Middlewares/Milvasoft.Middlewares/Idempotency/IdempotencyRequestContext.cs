using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;

namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// A request with an idempotency key, given to <see cref="IdempotencyOptions.KeyFactory"/> and <see cref="IdempotencyOptions.FingerprintFactory"/>.
/// </summary>
public sealed class IdempotencyRequestContext
{
    /// <summary>
    /// Context of the request.
    /// </summary>
    public HttpContext HttpContext { get; init; }

    /// <summary>
    /// The action the request is for, with its route template.
    /// </summary>
    public ActionDescriptor ActionDescriptor { get; init; }

    /// <summary>
    /// Id of the authenticated user. Null when the user is not authenticated or has no id.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Value of the key header. It is not longer than <see cref="IdempotencyOptions.MaxKeyLength"/> and contains only visible ASCII characters.
    /// </summary>
    public string ClientKey { get; init; }
}
