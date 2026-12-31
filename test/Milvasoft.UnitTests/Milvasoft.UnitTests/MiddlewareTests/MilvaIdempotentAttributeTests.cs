using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using Moq;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares idempotency unit tests.")]
public class MilvaIdempotentAttributeTests
{
    private const string _key = "4f1c1f5e-6a0e-4a51-9b7e-0a2f6f2b8c11";

    private readonly IdempotencyTestAction _action = new();

    [Fact]
    public async Task RepeatedRequest_ShouldGetTheSameResponseWithoutRunningAgain()
    {
        // Arrange
        _action.Handler = (controller, call) =>
        {
            controller.Response.Cookies.Append("session", "secret");
            controller.Response.Headers["X-Other"] = "other";

            return Task.FromResult<IActionResult>(new ContentResult { StatusCode = 201, Content = $"sipariş {call}", ContentType = "text/plain; charset=utf-8" });
        };
        await using var host = await StartAsync(o => o.StoredHeaders.Add("Set-Cookie"));

        // Act
        using var first = await SendAsync(host);
        using var second = await SendAsync(host);

        // Assert
        _action.CallCount.Should().Be(1);
        first.Headers.Contains("Set-Cookie").Should().BeTrue();
        first.Headers.Contains("Idempotency-Replayed").Should().BeFalse();
        second.StatusCode.Should().Be(HttpStatusCode.Created).And.Be(first.StatusCode);
        second.Content.Headers.ContentType.Should().Be(first.Content.Headers.ContentType);
        (await ReadAsync(second)).Should().Be("sipariş 1").And.Be(await ReadAsync(first));
        second.Headers.Contains("Set-Cookie").Should().BeFalse();
        second.Headers.Contains("X-Other").Should().BeFalse();
        second.Headers.GetValues("Idempotency-Replayed").Should().Equal("true");
    }

    [Fact]
    public async Task RepeatedRequest_ShouldGetTheLocationOfTheCreatedResource()
    {
        // Arrange
        _action.Handler = (controller, call) => Task.FromResult<IActionResult>(controller.Created($"/orders/{call}", new { call }));
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host);
        using var second = await SendAsync(host);

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.Created);
        second.Headers.Location.Should().Be("/orders/1").And.Be(first.Headers.Location);
    }

    [Fact]
    public async Task RepeatedRequest_WithoutResponseBody_ShouldGetNoBody()
    {
        // Arrange
        _action.Handler = (controller, _) => Task.FromResult<IActionResult>(controller.NoContent());
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host);
        using var second = await SendAsync(host);

        // Assert
        _action.CallCount.Should().Be(1);
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReadAsync(second)).Should().BeEmpty();
    }

    public static TheoryData<string, string[]> OtherCallers => new()
    {
        { "2", [] },
        { "1", ["tenant_id=acme_1"] },
        { "1", ["scope=other"] },
    };

    [Theory]
    [MemberData(nameof(OtherCallers))]
    public async Task SameKey_OfAnotherUserTenantOrScope_ShouldNotGetTheStoredResponse(string user, string[] claims)
    {
        // Arrange
        await using var host = await StartAsync(o => o.ScopeResolver = context => context.User.FindFirst("scope")?.Value);

        // Act
        using var first = await SendAsync(host, user: "1");
        using var second = await SendAsync(host, user: user, claims: claims);

        // Assert
        _action.CallCount.Should().Be(2);
        (await ReadAsync(first)).Should().Contain("1");
        (await ReadAsync(second)).Should().Contain("2");
        second.Headers.Contains("Idempotency-Replayed").Should().BeFalse();
    }

    [Fact]
    public async Task SameKey_OnAnotherMethod_ShouldRun()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host);
        using var second = await SendAsync(host, method: HttpMethod.Put);

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        _action.CallCount.Should().Be(2);
    }

    [Theory]
    [InlineData("/orders", "{\"amount\":1}", "/orders", "{\"amount\":2}")]
    [InlineData("/orders", "{\"amount\":1}", "/orders", "")]
    [InlineData("/orders?currency=EUR", "", "/orders?currency=USD", "")]
    [InlineData("/orders/1/pay", "", "/orders/2/pay", "")]
    public async Task SameKey_WithAnotherRequest_ShouldReturn422(string firstPath, string firstBody, string secondPath, string secondBody)
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, firstPath, firstBody);
        using var second = await SendAsync(host, secondPath, secondBody);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        await AssertErrorAsync(second, HttpStatusCode.UnprocessableEntity, IdempotencyMessageKeys.KeyReused);
        _action.CallCount.Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SameKey_WithALargeBodyThatDiffersAtTheEnd_ShouldReturn422(bool chunked)
    {
        // Arrange
        await using var host = await StartAsync();
        var body = new string('a', 1024 * 1024);

        // Act
        using var first = await SendAsync(host, body: body + "1", chunked: chunked);
        using var second = await SendAsync(host, body: body + "2", chunked: chunked);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Action_ShouldStillReadTheWholeBody()
    {
        // Arrange
        _action.Handler = async (controller, _) =>
        {
            using var reader = new StreamReader(controller.Request.Body);
            return controller.Content(await reader.ReadToEndAsync());
        };
        await using var host = await StartAsync();
        var body = new string('b', 100_000);

        // Act
        using var response = await SendAsync(host, body: body);

        // Assert
        (await ReadAsync(response)).Should().Be(body);
    }

    [Fact]
    public async Task ConcurrentRequests_ShouldRunOnceAndReturn409ToTheOthers()
    {
        // Arrange
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _action.Handler = async (controller, call) =>
        {
            await gate.Task;
            return controller.Ok(new { call });
        };
        await using var host = await StartAsync(o => o.RetryAfter = TimeSpan.FromMilliseconds(1500));

        // Act
        var pending = Enumerable.Range(0, 20).Select(_ => SendAsync(host)).ToList();
        var rejected = new List<HttpResponseMessage>();

        while (rejected.Count < 19)
        {
            var finished = await Task.WhenAny(pending);
            pending.Remove(finished);
            rejected.Add(await finished);
        }

        gate.SetResult();
        using var winner = await pending.Single();
        using var repeated = await SendAsync(host);

        // Assert
        _action.CallCount.Should().Be(1);
        winner.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(repeated)).Should().Be(await ReadAsync(winner));

        foreach (var response in rejected)
        {
            response.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(2));
            await AssertErrorAsync(response, HttpStatusCode.Conflict, IdempotencyMessageKeys.InProgress);
            response.Dispose();
        }
    }

    [Theory]
    [InlineData("status", HttpStatusCode.BadRequest)]
    [InlineData("redirect", HttpStatusCode.Found)]
    [InlineData("envelope", HttpStatusCode.OK)]
    [InlineData("exception", HttpStatusCode.InternalServerError)]
    public async Task FailedRequest_ShouldReleaseTheKey(string failure, HttpStatusCode expected)
    {
        // Arrange
        _action.Handler = (controller, call) => Task.FromResult<IActionResult>((call, failure) switch
        {
            (1, "status") => controller.BadRequest(new { error = "failed" }),
            (1, "redirect") => controller.Redirect("/elsewhere"),
            (1, "envelope") => controller.Ok(Response.Error("failed")),
            (1, _) => throw new InvalidOperationException("secret"),
            _ => controller.Ok(new { call })
        });
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host);
        using var second = await SendAsync(host);

        // Assert
        first.StatusCode.Should().Be(expected);

        if (failure is "status" or "envelope")
            (await ReadAsync(first)).Should().Contain("failed");

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        _action.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task ClientDisconnect_AfterTheActionStarted_ShouldStillStoreTheResponse()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _action.Handler = async (controller, call) =>
        {
            started.TrySetResult();
            await gate.Task;
            return controller.Ok(new { call });
        };
        await using var host = await StartAsync();
        using var cancellation = new CancellationTokenSource();

        // Act
        var first = SendAsync(host, cancellationToken: cancellation.Token);
        await started.Task;
        await cancellation.CancelAsync();
        await first.Invoking(t => t).Should().ThrowAsync<OperationCanceledException>();
        gate.SetResult();

        HttpResponseMessage second;

        do
        {
            second = await SendAsync(host);
        }
        while (second.StatusCode == HttpStatusCode.Conflict);

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        _action.CallCount.Should().Be(1);
        second.Dispose();
    }

    [Fact]
    public async Task LargeResponse_ShouldBeSentOnceAndNotReplayed()
    {
        // Arrange
        var body = new string('c', 100_000);
        _action.Handler = (controller, _) => Task.FromResult<IActionResult>(controller.Content(body));
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host);
        using var second = await SendAsync(host);

        // Assert
        (await ReadAsync(first)).Should().Be(body);
        await AssertErrorAsync(second, HttpStatusCode.Conflict, IdempotencyMessageKeys.ResponseNotStored);
        second.Headers.RetryAfter.Should().BeNull();
        _action.CallCount.Should().Be(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("tab\tkey")]
    [InlineData("long")]
    [InlineData("twice")]
    public async Task InvalidKey_ShouldReturn400(string key)
    {
        // Arrange
        await using var host = await StartAsync(o => o.MaxKeyLength = 32);
        string[] keys = key switch
        {
            "long" => [new string('k', 33)],
            "twice" => ["a", "b"],
            _ => [key]
        };

        // Act
        using var response = await SendAsync(host, keys: keys);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, IdempotencyMessageKeys.InvalidKey);
        _action.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task LongestAllowedKey_ShouldBeAccepted()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var response = await SendAsync(host, keys: [new string('~', 128)]);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task MissingKey_ShouldRunUnlessItIsRequired()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, keys: []);
        using var second = await SendAsync(host, keys: []);
        using var required = await SendAsync(host, "/orders/required", keys: []);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        _action.CallCount.Should().Be(2);
        await AssertErrorAsync(required, HttpStatusCode.BadRequest, IdempotencyMessageKeys.InvalidKey);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task AnonymousRequest_ShouldBeProtectedOnlyWhenEnabled(bool allowAnonymous, int expectedCallCount)
    {
        // Arrange
        await using var host = await StartAsync(o => o.AllowAnonymous = allowAnonymous);

        // Act
        using var first = await SendAsync(host, user: null);
        using var second = await SendAsync(host, user: null);

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        _action.CallCount.Should().Be(expectedCallCount);
    }

    [Fact]
    public async Task AuthenticatedUserWithoutId_ShouldNotShareAKey()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var response = await SendAsync(host, user: "");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        _action.CallCount.Should().Be(0);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.ServiceUnavailable, 0)]
    [InlineData(IdempotencyStoreFailureBehavior.Proceed, HttpStatusCode.OK, 1)]
    public async Task UnreachableStore_ShouldFollowTheOption(IdempotencyStoreFailureBehavior? behavior, HttpStatusCode expected, int expectedCallCount)
    {
        // Arrange
        var store = new Mock<IIdempotencyStore>();
        store.Setup(s => s.ReserveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new TimeoutException("redis-host"));
        await using var host = await StartAsync(o => o.StoreFailureBehavior = behavior ?? o.StoreFailureBehavior, store.Object);

        // Act
        using var response = await SendAsync(host);

        // Assert
        response.StatusCode.Should().Be(expected);
        _action.CallCount.Should().Be(expectedCallCount);
        (await ReadAsync(response)).Should().NotContain("redis-host");

        if (expected == HttpStatusCode.ServiceUnavailable)
            response.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task StoreThatFailsAfterTheAction_ShouldNotChangeTheResponse()
    {
        // Arrange
        var store = new Mock<IIdempotencyStore>();
        store.Setup(s => s.ReserveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync((string key, string fingerprint, TimeSpan _, CancellationToken _) => IdempotencyReservation.Acquired(key, fingerprint));
        store.Setup(s => s.CompleteAsync(It.IsAny<IdempotencyReservation>(), It.IsAny<IdempotentResponse>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new TimeoutException());
        await using var host = await StartAsync(store: store.Object);

        // Act
        using var response = await SendAsync(host);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(response)).Should().Contain("1");
        store.Verify(s => s.ReleaseAsync(It.IsAny<IdempotencyReservation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StoredKey_ShouldNotContainTheTextOfTheClientOrTheUser()
    {
        // Arrange
        var keys = new List<string>();
        var store = new Mock<IIdempotencyStore>();
        store.Setup(s => s.ReserveAsync(Capture.In(keys), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync((string key, string fingerprint, TimeSpan _, CancellationToken _) => IdempotencyReservation.Acquired(key, fingerprint));
        await using var host = await StartAsync(store: store.Object);

        // Act
        using var response = await SendAsync(host, user: "user@example.com");

        // Assert
        keys.Should().ContainSingle().Which.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public async Task MissingStore_ShouldNotRunTheAction()
    {
        // Arrange
        await using var host = await MiddlewareTestHost.StartAsync(services => services.AddSingleton(_action)
                                                                                       .AddMilvaIdempotency()
                                                                                       .AddMvcCore()
                                                                                       .AddApplicationPart(typeof(IdempotencyTestController).Assembly),
                                                                   app => app.MapControllers());

        // Act
        using var response = await SendAsync(host);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        _action.CallCount.Should().Be(0);
    }

    [Fact]
    public void AddMilvaIdempotency_WithInvalidDuration_ShouldFail()
    {
        // Arrange
        using var provider = new ServiceCollection().AddMilvaIdempotency(o => o.ReservationDuration = TimeSpan.Zero).BuildServiceProvider();

        // Act
        Action act = () => _ = provider.GetRequiredService<IOptions<IdempotencyOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>();
    }

    private Task<MiddlewareTestHost> StartAsync(Action<IdempotencyOptions> configure = null, IIdempotencyStore store = null)
        => MiddlewareTestHost.StartAsync(services =>
        {
            if (store != null)
                services.AddSingleton(store);

            services.AddSingleton(_action)
                    .AddMilvaIdempotency(configure)
                    .AddMilvaInMemoryIdempotencyStore()
                    .AddMvcCore()
                    .AddApplicationPart(typeof(IdempotencyTestController).Assembly);
        }, app => app.MapControllers());

    private static async Task<HttpResponseMessage> SendAsync(MiddlewareTestHost host,
                                                             string path = "/orders",
                                                             string body = "{}",
                                                             string user = "1",
                                                             string[] claims = null,
                                                             string[] keys = null,
                                                             HttpMethod method = null,
                                                             bool chunked = false,
                                                             CancellationToken? cancellationToken = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        request.Headers.TransferEncodingChunked = chunked;

        if (user != null)
            request.Headers.TryAddWithoutValidation(MiddlewareTestHost.UserHeader, user);

        foreach (var claim in claims ?? [])
            request.Headers.TryAddWithoutValidation(MiddlewareTestHost.ClaimHeader, claim);

        // HttpClient joins more than one value with a comma.
        foreach (var key in keys ?? [_key])
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);

        return await host.Client.SendAsync(request, cancellationToken ?? TestContext.Current.CancellationToken);
    }

    private static Task<string> ReadAsync(HttpResponseMessage response) => response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode statusCode, string messageKey)
    {
        response.StatusCode.Should().Be(statusCode);

        using var document = JsonDocument.Parse(await ReadAsync(response));

        document.RootElement.GetProperty("isSuccess").GetBoolean().Should().BeFalse();
        document.RootElement.GetProperty("messages")[0].GetProperty("key").GetString().Should().Be(messageKey);
    }
}
