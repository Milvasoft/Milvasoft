using Microsoft.AspNetCore.Http;

namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// What happens to a request with an idempotency key when the store cannot be reached.
/// </summary>
public enum IdempotencyStoreFailureBehavior
{
    /// <summary>
    /// The request is answered with 503 and does not run. The client can safely try again with the same key.
    /// </summary>
    Reject,

    /// <summary>
    /// The request runs without protection. A repeated request can then run twice.
    /// </summary>
    Proceed
}

/// <summary>
/// Options of <see cref="MilvaIdempotentAttribute"/>.
/// </summary>
public class IdempotencyOptions
{
    /// <summary>
    /// Name of the request header that carries the key of the client.
    /// </summary>
    public string HeaderName { get; set; } = "Idempotency-Key";

    /// <summary>
    /// Longest accepted key. Longer keys are answered with 400.
    /// </summary>
    public int MaxKeyLength { get; set; } = 128;

    /// <summary>
    /// Largest stored response body in bytes. The first client gets a larger response as usual, but a repeated request is answered with 409
    /// because its response cannot be replayed. It does not run again.
    /// </summary>
    public int MaxResponseBodySize { get; set; } = 64 * 1024;

    /// <summary>
    /// How long a key stays reserved when the server stops before it completes or releases the key. It must be longer than the slowest
    /// marked action: when it ends while the action runs, a repeated request runs the action again.
    /// </summary>
    public TimeSpan ReservationDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long the response of a completed request is kept.
    /// </summary>
    public TimeSpan RetentionPeriod { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Value of the <c>Retry-After</c> header of the answers "still in progress" (409) and "store unavailable" (503). Rounded up to seconds.
    /// </summary>
    public TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Also protects requests without an authenticated user. Their keys belong to the address of the connection, so a repeated request from
    /// another address runs again, and clients behind the same address share their keys. Off by default, such requests then run without protection.
    /// </summary>
    public bool AllowAnonymous { get; set; }

    /// <summary>
    /// What happens when the store cannot be reached. Default is <see cref="IdempotencyStoreFailureBehavior.Reject"/>.
    /// </summary>
    public IdempotencyStoreFailureBehavior StoreFailureBehavior { get; set; } = IdempotencyStoreFailureBehavior.Reject;

    /// <summary>
    /// Returns an additional part of the key, for example the organization the user has selected, or the authentication scheme when the user
    /// ids of two schemes overlap. The user, the tenant, the HTTP method and the route are always part of the key.
    /// </summary>
    public Func<HttpContext, string> ScopeResolver { get; set; }

    /// <summary>
    /// Response headers that are stored and replayed besides the content type. <c>Set-Cookie</c> is never stored, also when it is added here.
    /// </summary>
    public ISet<string> StoredHeaders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Location" };

    /// <summary>
    /// Status code of the answer to a key that was used before with another request. Default is 422.
    /// </summary>
    public int KeyReusedStatusCode { get; set; } = StatusCodes.Status422UnprocessableEntity;

    /// <summary>
    /// Localizer key of the answer to a key that was used before with another request.
    /// </summary>
    public string KeyReusedMessageKey { get; set; } = IdempotencyMessageKeys.KeyReused;

    /// <summary>
    /// Status code of the answer while the first request with the key is still running. Default is 409.
    /// </summary>
    public int InProgressStatusCode { get; set; } = StatusCodes.Status409Conflict;

    /// <summary>
    /// Localizer key of the answer while the first request with the key is still running.
    /// </summary>
    public string InProgressMessageKey { get; set; } = IdempotencyMessageKeys.InProgress;

    /// <summary>
    /// Additional check of the key the client sent, for example its characters when a store keeps it as it is. A key it returns false for is
    /// answered with 400. The length and the visible ASCII characters are always checked first.
    /// </summary>
    public Func<string, bool> ClientKeyValidator { get; set; }

    /// <summary>
    /// Creates the key that is given to the store, for a store with its own key format such as a table with the user id in its primary key.
    /// By default the key is a hash of the user, the tenant, <see cref="ScopeResolver"/>, the HTTP method, the route and the key of the client.
    /// </summary>
    /// <remarks>
    /// The key decides who gets a stored response. It must contain <see cref="IdempotencyRequestContext.UserId"/>, and the tenant when user
    /// ids are only unique within a tenant. Without them a user receives the response of another one. <see cref="ScopeResolver"/> is not used.
    /// Return null to run the request without protection, for example when there is no user id.
    /// </remarks>
    public Func<IdempotencyRequestContext, string> KeyFactory { get; set; }

    /// <summary>
    /// Creates the fingerprint that tells whether a repeated key belongs to the same request. By default it is a hash of the path, the
    /// query string and the whole body. The body can be read, it is set back to its start afterwards.
    /// </summary>
    /// <remarks>
    /// What is left out is not compared: a request that differs only there gets the stored response of the first one and does not run.
    /// </remarks>
    public Func<IdempotencyRequestContext, CancellationToken, Task<string>> FingerprintFactory { get; set; }
}
