using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Core.Exceptions;
using Milvasoft.Identity.Builder;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.ExceptionHandling;
using Milvasoft.Middlewares.SecurityStamp;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using System.Net;
using System.Security.Claims;

namespace Milvasoft.UnitTests.MiddlewareTests;

/// <summary>
/// Settings for an application with its own store, claims and answer to a failed store. <see cref="AddApplicationContract"/> is such a
/// configuration.
/// </summary>
[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares security stamp customization unit tests.")]
public class SecurityStampCustomizationTests
{
    private readonly StampTable _table = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public void Options_ShouldKeepTheDefaults()
    {
        // Act
        var options = new SecurityStampOptions();

        // Assert
        options.RethrowStoreExceptions.Should().BeFalse();
        options.StampClaimType.Should().Be("security_stamp");
    }

    [Theory]
    [InlineData("7", "current", HttpStatusCode.OK)]
    [InlineData("7", "old", HttpStatusCode.Unauthorized)]
    [InlineData("7", null, HttpStatusCode.Unauthorized)]
    [InlineData("8", "current", HttpStatusCode.Unauthorized)]
    [InlineData("not-a-number", "current", HttpStatusCode.Unauthorized)]
    [InlineData(null, "current", HttpStatusCode.Unauthorized)]
    public async Task ApplicationContract_ShouldAskTheStoreOfTheApplicationForTheUserOfItsClaim(string userId, string stamp, HttpStatusCode expected)
    {
        // Arrange
        await using var host = await StartAsync(AddApplicationContract);

        // Act
        using var response = await SendAsync(host, userId, stamp);

        // Assert
        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task ApplicationContract_WithoutUser_ShouldNotCreateTheStore()
    {
        // Arrange
        await using var host = await StartAsync(AddApplicationContract);

        // Act
        using var anonymous = await host.Client.GetAsync("/", CancellationToken);
        var createdForAnonymous = _table.StoreCount;
        using var authenticated = await SendAsync(host, "7", "current");

        // Assert
        anonymous.StatusCode.Should().Be(HttpStatusCode.OK);
        createdForAnonymous.Should().Be(0);
        authenticated.StatusCode.Should().Be(HttpStatusCode.OK);
        _table.StoreCount.Should().Be(1);
    }

    [Fact]
    public async Task ApplicationContract_WhenTheStoreFails_ShouldReturnTheStatusCodeOfTheException()
    {
        // Arrange
        _table.Exception = new InvalidOperationException("secret detail");
        await using var host = await StartAsync(AddApplicationContract);

        // Act
        using var response = await SendAsync(host, "7", "current");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await response.Content.ReadAsStringAsync(CancellationToken)).Should().NotContain("passed").And.NotContain("secret detail").And.NotContain("SessionValidationUnavailable");
    }

    [Fact]
    public async Task RethrowStoreExceptions_ShouldLetTheExceptionResolverChooseTheAnswer()
    {
        // Arrange
        _table.Exception = new TimeoutException();
        await using var host = await StartAsync(services =>
        {
            AddApplicationContract(services);
            services.AddMilvaExceptionHandling(o => o.ExceptionResolver = e => e is TimeoutException ? new ExceptionMapping(StatusCodes.Status504GatewayTimeout, "DatabaseTimeout") : null);
        });

        // Act
        using var response = await SendAsync(host, "7", "current");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.GatewayTimeout);
        (await response.Content.ReadAsStringAsync(CancellationToken)).Should().Contain("DatabaseTimeout");
    }

    [Fact]
    public async Task OwnStore_WithDefaultOptions_WhenItFails_ShouldReturn503()
    {
        // Arrange
        _table.Exception = new TimeoutException();
        await using var host = await StartAsync(services => services.AddMilvaCurrentUser(o => o.UserIdClaimType = "uid")
                                                                    .AddMilvaSecurityStampValidationWithStore<ApplicationStampStore>(o => o.StampClaimType = "sstamp"));

        // Act
        using var response = await SendAsync(host, "7", "current");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(CancellationToken)).Should().Contain("SessionValidationUnavailable");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithStore_ShouldBeTheOnlyStoreInAnyOrder(bool isFirst)
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(_table);

        if (isFirst)
            services.AddMilvaSecurityStampValidationWithStore<ApplicationStampStore>();

        services.AddMilvaSecurityStampValidation<TestSecurityStampSource>();

        if (!isFirst)
            services.AddMilvaSecurityStampValidationWithStore<ApplicationStampStore>();

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        // Act
        var stores = scope.ServiceProvider.GetServices<ISecurityStampStore>();

        // Assert
        stores.Should().ContainSingle().Which.Should().BeOfType<ApplicationStampStore>();
    }

    [Fact]
    public void WithStore_ShouldNotRegisterASourceOrTheInMemoryCache()
    {
        // Act
        var services = new ServiceCollection().AddMilvaSecurityStampValidationWithStore<ApplicationStampStore>();

        // Assert
        services.Should().NotContain(d => d.ServiceType == typeof(ISecurityStampSource) || d.ServiceType.Name == "SecurityStampCache");
        new ServiceCollection().AddMilvaSecurityStampValidation<TestSecurityStampSource>().Should().Contain(d => d.ServiceType.Name == "SecurityStampCache");
    }

    [Fact]
    public void UseMilvaSecurityStampValidation_WithAStoreButWithoutSource_ShouldStillThrow()
    {
        // Arrange: a store of a package that was registered without the validation.
        var app = new ApplicationBuilder(new ServiceCollection().AddScoped<ISecurityStampStore, ApplicationStampStore>().BuildServiceProvider());

        // Act
        var act = () => app.UseMilvaSecurityStampValidation();

        // Assert
        act.Should().Throw<MilvaDeveloperException>();
    }

    // The same configuration is documented in docs/ai/middlewares.md.
    private static void AddApplicationContract(IServiceCollection services)
    {
        services.AddMilvaCurrentUser(o => o.UserIdClaimType = "uid");
        services.AddMilvaSecurityStampValidationWithStore<ApplicationStampStore>(o =>
        {
            o.StampClaimType = "sstamp";
            o.RethrowStoreExceptions = true;
        });
    }

    private Task<MiddlewareTestHost> StartAsync(Action<IServiceCollection> configureServices)
        => MiddlewareTestHost.StartAsync(services =>
        {
            services.AddSingleton(_table);
            configureServices(services);
        }, app =>
        {
            app.Use((context, next) =>
            {
                if (context.Request.Headers.ContainsKey("Test-Authenticated"))
                {
                    var claims = new[] { "uid", "sstamp" }.Where(context.Request.Headers.ContainsKey).Select(name => new Claim(name, context.Request.Headers[name].ToString()));

                    context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
                }

                return next(context);
            });
            app.UseMilvaSecurityStampValidation();
            app.Run(context => context.Response.WriteAsync("passed"));
        });

    private static async Task<HttpResponseMessage> SendAsync(MiddlewareTestHost host, string userId, string stamp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");

        request.Headers.Add("Test-Authenticated", "true");

        if (userId != null)
            request.Headers.Add("uid", userId);

        if (stamp != null)
            request.Headers.Add("sstamp", stamp);

        return await host.Client.SendAsync(request, CancellationToken);
    }

    private sealed class StampTable
    {
        public Dictionary<int, string> Stamps { get; } = new() { [7] = "current" };
        public Exception Exception { get; set; }
        public int StoreCount { get; set; }
    }

    private sealed class ApplicationStampStore : ISecurityStampStore
    {
        private readonly StampTable _table;

        public ApplicationStampStore(StampTable table)
        {
            _table = table;
            _table.StoreCount++;
        }

        public Task<string> GetAsync(string userId, CancellationToken cancellationToken = default)
            => _table.Exception != null
                ? Task.FromException<string>(_table.Exception)
                : Task.FromResult(int.TryParse(userId, out var id) ? _table.Stamps.GetValueOrDefault(id) : null);

        public Task InvalidateAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
