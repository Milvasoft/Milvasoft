using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Milvasoft.Core.Exceptions;
using Milvasoft.Identity.Accessor;

namespace Milvasoft.Middlewares.Idempotency;

/// <summary>
/// Makes an action safe to repeat. The client sends the same key in the <c>Idempotency-Key</c> header for every attempt of one operation;
/// the first request runs and the following ones get its response.
/// </summary>
/// <remarks>
/// <para>
/// A key belongs to the user, the tenant, the HTTP method and the route. The same key with another path, query string or body is answered
/// with 422. While the first request runs, others are answered with 409 and <c>Retry-After</c>.
/// </para>
/// <para>
/// Only successful (2xx) responses are stored. After an error or an exception the key is released and the client can try again. A
/// response envelope with <c>IsSuccess</c> false is an error, whatever its HTTP status code is.
/// </para>
/// <para>
/// Requests without the header run without protection unless <see cref="Required"/> is set. Requests without an authenticated user run
/// without protection unless <see cref="IdempotencyOptions.AllowAnonymous"/> is set.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MilvaIdempotentAttribute : Attribute, IFilterFactory, IOrderedFilter
{
    /// <summary>
    /// Answers requests without the header with 400.
    /// </summary>
    public bool Required { get; set; }

    /// <inheritdoc/>
    public int Order { get; set; }

    /// <inheritdoc/>
    public bool IsReusable => false;

    /// <inheritdoc/>
    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
    {
        var store = serviceProvider.GetService<IIdempotencyStore>()
            ?? throw new MilvaDeveloperException($"There is no {nameof(IIdempotencyStore)}. Register one next to AddMilvaIdempotency, for example with AddMilvaInMemoryIdempotencyStore.");

        return new IdempotencyFilter(Required,
                                     store,
                                     serviceProvider.GetRequiredService<ICurrentUser>(),
                                     serviceProvider.GetRequiredService<IOptions<IdempotencyOptions>>().Value,
                                     serviceProvider.GetRequiredService<ILogger<MilvaIdempotentAttribute>>());
    }
}
