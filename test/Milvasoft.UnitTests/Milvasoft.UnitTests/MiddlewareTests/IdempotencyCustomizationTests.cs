using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Milvasoft.Middlewares.Idempotency;
using Milvasoft.UnitTests.MiddlewareTests.Fixtures;
using Moq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

/// <summary>
/// Settings that adapt idempotent actions to an application with its own key format and answers. <see cref="ApplicationContract"/> is such a
/// configuration: the key of the client belongs to the user on all endpoints, and another request with the key is a 409.
/// </summary>
[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares idempotency customization unit tests.")]
public class IdempotencyCustomizationTests
{
    private const string _key = "4f1c1f5e-6a0e-4a51-9b7e-0a2f6f2b8c11";

    private readonly IdempotencyTestAction _action = new();

    [Fact]
    public void Options_ShouldKeepTheDefaults()
    {
        // Act
        var options = new IdempotencyOptions();

        // Assert
        options.KeyReusedStatusCode.Should().Be(422);
        options.KeyReusedMessageKey.Should().Be("IdempotencyKeyReused");
        options.InProgressStatusCode.Should().Be(409);
        options.InProgressMessageKey.Should().Be("IdempotentRequestInProgress");
        options.ClientKeyValidator.Should().BeNull();
        options.KeyFactory.Should().BeNull();
        options.FingerprintFactory.Should().BeNull();
    }

    [Theory]
    [InlineData(200, 409)]
    [InlineData(409, 500)]
    public void AddMilvaIdempotency_WithStatusCodeThatIsNoClientError_ShouldFail(int keyReused, int inProgress)
    {
        // Arrange
        using var provider = new ServiceCollection().AddMilvaIdempotency(o =>
        {
            o.KeyReusedStatusCode = keyReused;
            o.InProgressStatusCode = inProgress;
        }).BuildServiceProvider();

        // Act
        Action act = () => _ = provider.GetRequiredService<IOptions<IdempotencyOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>();
    }

    [Fact]
    public async Task ApplicationContract_SameKeyWithTheSameRequest_ShouldReplayTheFirstResponse()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, "/orders", "{\"name\":\"a\"}");
        using var second = await SendAsync(host, "/orders", "{\"name\":\"a\"}");
        using var otherQuery = await SendAsync(host, "/orders?page=2", "{\"name\":\"a\"}");

        // Assert
        _action.CallCount.Should().Be(1);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(second)).Should().Be(await ReadAsync(first));
        (await ReadAsync(otherQuery)).Should().Be(await ReadAsync(first));
    }

    [Theory]
    [InlineData("/orders", "{\"name\":\"b\"}")]
    [InlineData("/orders/1/pay", "{\"name\":\"a\"}")]
    public async Task ApplicationContract_SameKeyWithAnotherRequest_ShouldReturn409(string path, string body)
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, "/orders", "{\"name\":\"a\"}");
        using var second = await SendAsync(host, path, body);

        // Assert
        await AssertErrorAsync(second, HttpStatusCode.Conflict, "IdempotencyKeyReused");
        _action.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task ApplicationContract_WhileTheFirstRequestRuns_ShouldReturn409WithTheConfiguredKey()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _action.Handler = async (controller, call) =>
        {
            started.SetResult();
            await gate.Task;
            return controller.Ok(new { call });
        };
        await using var host = await StartAsync();

        // Act
        var first = SendAsync(host);
        await started.Task;
        using var second = await SendAsync(host);
        gate.SetResult();
        using var firstResponse = await first;

        // Assert
        await AssertErrorAsync(second, HttpStatusCode.Conflict, "RequestInProgress");
        second.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(1));
        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("not a valid key")]
    [InlineData("key;drop")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123x")]
    public async Task ApplicationContract_WithMalformedKey_ShouldReturn400(string key)
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var response = await SendAsync(host, key: key);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "InvalidIdempotencyKey");
        _action.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task ApplicationContract_ShouldGiveTheStoreItsKeyAndFingerprintFormat()
    {
        // Arrange
        var keys = new List<string>();
        var fingerprints = new List<string>();
        var store = new Mock<IIdempotencyStore>();
        store.Setup(s => s.ReserveAsync(Capture.In(keys), Capture.In(fingerprints), TimeSpan.FromSeconds(60), It.IsAny<CancellationToken>()))
             .ReturnsAsync((string key, string fingerprint, TimeSpan _, CancellationToken _) => IdempotencyReservation.Acquired(key, fingerprint));
        await using var host = await StartAsync(store.Object);

        // Act
        using var response = await SendAsync(host, "/orders/7/pay", "{\"name\":\"a\"}", user: "42");

        // Assert
        keys.Should().Equal($"42:{_key}");
        fingerprints.Should().Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("POST orders/{id}/pay{\"name\":\"a\"}"))));
    }

    [Fact]
    public async Task ApplicationContract_ShouldNotShareKeysBetweenUsers()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, user: "1");
        using var second = await SendAsync(host, user: "2");

        // Assert
        _action.CallCount.Should().Be(2);
        (await ReadAsync(second)).Should().NotBe(await ReadAsync(first));
    }

    [Fact]
    public async Task ApplicationContract_WithoutUserId_ShouldRunWithoutProtection()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        using var first = await SendAsync(host, user: "");
        using var second = await SendAsync(host, user: "");

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        _action.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task FingerprintFactory_ShouldLeaveTheBodyReadableForTheAction()
    {
        // Arrange
        _action.Handler = async (controller, _) =>
        {
            using var reader = new StreamReader(controller.Request.Body);
            return controller.Content(await reader.ReadToEndAsync());
        };
        await using var host = await StartAsync();

        // Act
        using var response = await SendAsync(host, body: "{\"name\":\"a\"}");

        // Assert
        (await ReadAsync(response)).Should().Be("{\"name\":\"a\"}");
    }

    // The same configuration is documented in docs/ai/middlewares.md.
    private static void ApplicationContract(IdempotencyOptions options)
    {
        options.MaxKeyLength = 64;
        options.ClientKeyValidator = key => key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
        options.MaxResponseBodySize = 16 * 1024;
        options.ReservationDuration = TimeSpan.FromSeconds(60);
        options.KeyReusedStatusCode = StatusCodes.Status409Conflict;
        options.InProgressMessageKey = "RequestInProgress";
        options.KeyFactory = request => request.UserId == null ? null : $"{request.UserId}:{request.ClientKey}";
        options.FingerprintFactory = async (request, cancellationToken) =>
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            hash.AppendData(Encoding.UTF8.GetBytes($"{request.HttpContext.Request.Method} {request.ActionDescriptor.AttributeRouteInfo?.Template}"));

            var buffer = new byte[8 * 1024];
            int read;

            while ((read = await request.HttpContext.Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
                hash.AppendData(buffer, 0, read);

            return Convert.ToHexString(hash.GetHashAndReset());
        };
    }

    private Task<MiddlewareTestHost> StartAsync(IIdempotencyStore store = null)
        => MiddlewareTestHost.StartAsync(services =>
        {
            if (store != null)
                services.AddSingleton(store);

            services.AddSingleton(_action)
                    .AddMilvaIdempotency(ApplicationContract)
                    .AddMilvaInMemoryIdempotencyStore()
                    .AddMvcCore()
                    .AddApplicationPart(typeof(IdempotencyTestController).Assembly);
        }, app => app.MapControllers());

    private static async Task<HttpResponseMessage> SendAsync(MiddlewareTestHost host, string path = "/orders", string body = "{}", string user = "1", string key = _key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        request.Headers.TryAddWithoutValidation(MiddlewareTestHost.UserHeader, user);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);

        return await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static Task<string> ReadAsync(HttpResponseMessage response) => response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode statusCode, string messageKey)
    {
        response.StatusCode.Should().Be(statusCode);

        using var document = JsonDocument.Parse(await ReadAsync(response));

        document.RootElement.GetProperty("statusCode").GetInt32().Should().Be((int)statusCode);
        document.RootElement.GetProperty("messages")[0].GetProperty("key").GetString().Should().Be(messageKey);
    }
}
