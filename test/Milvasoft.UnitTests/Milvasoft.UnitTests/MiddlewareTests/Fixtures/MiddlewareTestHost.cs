using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.SecurityStamp;
using System.Security.Claims;

namespace Milvasoft.UnitTests.MiddlewareTests.Fixtures;

/// <summary>
/// Application on a local port with the exception handling middleware. The user of a request comes from the test headers.
/// </summary>
public sealed class MiddlewareTestHost : IAsyncDisposable
{
    public const string UserHeader = "Test-User";
    public const string ClaimHeader = "Test-Claim";

    private readonly WebApplication _app;

    private MiddlewareTestHost(WebApplication app)
    {
        _app = app;
        Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { BaseAddress = new Uri(app.Urls.First()) };
    }

    public HttpClient Client { get; }

    public static async Task<MiddlewareTestHost> StartAsync(Action<IServiceCollection> configureServices, Action<WebApplication> configureApp)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        configureServices(builder.Services);

        var app = builder.Build();

        app.UseMilvaExceptionHandling();
        app.UseRouting();
        app.Use((context, next) =>
        {
            SetUser(context);
            return next(context);
        });

        configureApp(app);

        await app.StartAsync(TestContext.Current.CancellationToken);

        return new MiddlewareTestHost(app);
    }

    public async Task InvalidateAsync(string userId)
    {
        await using var scope = _app.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ISecurityStampStore>().InvalidateAsync(userId, TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        Client.Dispose();

        return _app.DisposeAsync();
    }

    /// <summary>
    /// The user header carries the id, empty for a user without an id. Each claim header has the form type=value.
    /// </summary>
    private static void SetUser(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(UserHeader, out var user))
            return;

        var claims = context.Request.Headers[ClaimHeader].Select(c => new Claim(c[..c.IndexOf('=')], c[(c.IndexOf('=') + 1)..])).ToList();

        if (!string.IsNullOrEmpty(user))
            claims.Add(new Claim(ClaimTypes.NameIdentifier, user.ToString()));

        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }
}
