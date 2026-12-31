using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Milvasoft.Identity.Accessor;
using Milvasoft.Middlewares.Http;
using System.Security.Cryptography;
using System.Text;

namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// Compares the stamp in the token of an authenticated request with the current stamp of the user.
/// </summary>
/// <remarks>
/// A request whose stamp is missing or not the current one, whose user is unknown or has no id is rejected with 401. When the current stamp
/// cannot be read the request is rejected with 503. Requests without an authenticated user pass, authorization decides about them.
/// The response is written by the exception handling middleware.
/// </remarks>
/// <param name="next">Next middleware.</param>
/// <param name="options">Options of the validation.</param>
/// <param name="logger">Logger of the middleware.</param>
public class MilvaSecurityStampValidationMiddleware(RequestDelegate next,
                                                    IOptions<SecurityStampOptions> options,
                                                    ILogger<MilvaSecurityStampValidationMiddleware> logger)
{
    private const string _unavailableMessageKey = "SessionValidationUnavailable";

    private readonly RequestDelegate _next = next;
    private readonly SecurityStampOptions _options = options.Value;
    private readonly ILogger<MilvaSecurityStampValidationMiddleware> _logger = logger;

    /// <summary>
    /// Validates the request and calls the next middleware.
    /// </summary>
    /// <param name="context">Context of the request.</param>
    /// <param name="currentUser">User of the request.</param>
    /// <param name="store">Current stamps.</param>
    /// <returns></returns>
    public async Task InvokeAsync(HttpContext context, ICurrentUser currentUser, ISecurityStampStore store)
    {
        if (currentUser.IsAuthenticated && _options.IsExempt?.Invoke(context) != true)
            await ValidateAsync(context, currentUser, store);

        await _next(context);
    }

    private async Task ValidateAsync(HttpContext context, ICurrentUser currentUser, ISecurityStampStore store)
    {
        var stamp = currentUser.FindClaimValue(_options.StampClaimType);

        if (stamp == null && !_options.RejectMissingStamp)
            return;

        var userId = currentUser.UserId;

        if (string.IsNullOrEmpty(stamp) || string.IsNullOrWhiteSpace(userId))
            context.Response.ThrowWithUnauthorized();

        var currentStamp = await GetCurrentStampAsync(context, userId, store);

        if (string.IsNullOrEmpty(currentStamp) || !AreEqual(stamp, currentStamp))
            context.Response.ThrowWithUnauthorized();
    }

    private async Task<string> GetCurrentStampAsync(HttpContext context, string userId, ISecurityStampStore store)
    {
        try
        {
            return await store.GetAsync(userId, context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogError(ex, "The current security stamp could not be read, the request is rejected.");

            context.Response.Throw(StatusCodes.Status503ServiceUnavailable, _unavailableMessageKey, ex);

            return null;
        }
    }

    private static bool AreEqual(string left, string right) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
