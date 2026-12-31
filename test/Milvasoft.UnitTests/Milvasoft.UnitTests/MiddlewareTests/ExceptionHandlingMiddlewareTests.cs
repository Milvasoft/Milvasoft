using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Middlewares;
using Milvasoft.Middlewares.ExceptionHandling;
using Milvasoft.Types.Classes;
using Moq;
using System.Globalization;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares exception handling unit tests.")]
public class ExceptionHandlingMiddlewareTests
{
    #region Unhandled exceptions

    [Fact]
    public async Task InvokeAsync_WithUnhandledException_ShouldReturn500WithoutExceptionDetails()
    {
        // Arrange
        var exception = new InvalidOperationException("outer-detail", new ArgumentException("inner-detail"));

        // Act
        var result = await InvokeAsync(_ => throw exception);

        // Assert
        result.Context.Response.StatusCode.Should().Be(500);
        result.Context.Response.ContentType.Should().StartWith("application/json");
        result.Context.Response.Headers.CacheControl.ToString().Should().Be("no-store");
        result.Body.Should().NotContain("outer-detail").And.NotContain("inner-detail").And.NotContain("InvalidOperationException").And.NotContain(" at ");

        var envelope = result.Envelope;
        envelope.GetProperty("isSuccess").GetBoolean().Should().BeFalse();
        envelope.GetProperty("statusCode").GetInt32().Should().Be(500);
        result.MessageKey.Should().Be("UnhandledException");
        result.Message.Should().Be("An error occured while processing!");
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error && e.Exception == exception);
        result.Context.Features.Get<IExceptionHandlerFeature>().Error.Should().BeSameAs(exception);
    }

    [Fact]
    public async Task InvokeAsync_WithIncludeExceptionDetails_ShouldWriteExceptionToResponse()
    {
        // Act
        var result = await InvokeAsync(_ => throw new InvalidOperationException("outer-detail", new ArgumentException("inner-detail")),
                                       o => o.IncludeExceptionDetails = true);

        // Assert
        result.Body.Should().Contain("ExceptionDetails").And.Contain("outer-detail").And.Contain("inner-detail");
    }

    [Fact]
    public async Task InvokeAsync_WithoutException_ShouldNotChangeResponse()
    {
        // Act
        var result = await InvokeAsync(context => context.Response.WriteAsync("ok"));

        // Assert
        result.Context.Response.StatusCode.Should().Be(200);
        result.Body.Should().Be("ok");
        result.Logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task InvokeAsync_WithBufferedContentBeforeException_ShouldDropItAndContentHeaders()
    {
        // Act
        var result = await InvokeAsync(async context =>
        {
            context.Response.Headers.ContentLength = 7;
            context.Response.Headers.ContentDisposition = "attachment";
            context.Response.Headers["X-Kept"] = "1";
            await context.Response.WriteAsync("partial");
            throw new InvalidOperationException();
        });

        // Assert
        result.Body.Should().NotContain("partial");
        result.Context.Response.Headers.ContentDisposition.Should().BeEmpty();
        result.Context.Response.Headers["X-Kept"].ToString().Should().Be("1");
        result.MessageKey.Should().Be("UnhandledException");
    }

    #endregion

    #region User friendly exceptions

    [Fact]
    public async Task InvokeAsync_WithUserFriendlyException_ShouldReturnLocalizedMessage()
    {
        // Arrange
        var localizer = CreateLocalizer(("OutOfStock", "No stock left."));

        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException("OutOfStock"), localizer: localizer);

        // Assert
        result.Context.Response.StatusCode.Should().Be(400);
        result.MessageKey.Should().Be("OutOfStock");
        result.Message.Should().Be("No stock left.");
        result.Logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task InvokeAsync_WithExceptionObjects_ShouldPassThemToTheLocalizer()
    {
        // Arrange
        var localizer = CreateLocalizer(("MaxCount", "At most {0} items."));

        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException("MaxCount", new object[] { 5 }), localizer: localizer);

        // Assert
        result.Message.Should().Be("At most 5 items.");
    }

    [Theory]
    [InlineData("OutOfStock", "OutOfStock")]
    [InlineData("A plain text with {braces}", "A plain text with {braces}")]
    public async Task InvokeAsync_WithoutResource_ShouldReturnTheExceptionMessage(string message, string expected)
    {
        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException(message), localizer: CreateLocalizer());

        // Assert
        result.Message.Should().Be(expected);
    }

    [Fact]
    public async Task InvokeAsync_WithUseLocalizerKeyFalse_ShouldReturnMessageAsItIs()
    {
        // Arrange
        var localizer = CreateLocalizer(("Text", "Translated"));

        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException("Text", useLocalizerKey: false), localizer: localizer);

        // Assert
        result.Message.Should().Be("Text");
    }

    [Fact]
    public async Task InvokeAsync_WhenLocalizerThrows_ShouldStillReturnTheEnvelope()
    {
        // Arrange
        var localizer = new Mock<IMilvaLocalizer>();
        localizer.Setup(l => l[It.IsAny<string>()]).Throws(new InvalidOperationException("localizer-failure"));

        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException("OutOfStock"), localizer: localizer.Object);

        // Assert
        result.Context.Response.StatusCode.Should().Be(400);
        result.Message.Should().Be("OutOfStock");
        result.Body.Should().NotContain("localizer-failure");
    }

    [Theory]
    [InlineData(401, "Unauthorized")]
    [InlineData(403, "Forbidden")]
    [InlineData(419, "SessionTimeout")]
    [InlineData(429, "TooManyRequests")]
    [InlineData(422, "Failed")]
    public async Task InvokeAsync_WithStatusCodeOnResponseAndNoMessage_ShouldKeepStatusAndUseDefaultKey(int statusCode, string expectedKey)
    {
        // Act
        var result = await InvokeAsync(context =>
        {
            context.Response.StatusCode = statusCode;
            throw new MilvaUserFriendlyException();
        });

        // Assert
        result.Context.Response.StatusCode.Should().Be(statusCode);
        result.MessageKey.Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(MilvaException.NotLoggedInUser, 401)]
    [InlineData(MilvaException.CannotFindEntity, 404)]
    [InlineData(MilvaException.AddingNewEntityWithExistsId, 409)]
    [InlineData(MilvaException.DeletingEntityWithRelations, 409)]
    [InlineData(MilvaException.AnotherLoginExists, 409)]
    [InlineData(MilvaException.CannotUpdateOrDeleteDefaultRecord, 409)]
    [InlineData(MilvaException.InvalidParameter, 400)]
    public async Task InvokeAsync_WithExceptionCode_ShouldReturnMatchingStatusCode(MilvaException code, int expectedStatusCode)
    {
        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException(code));

        // Assert
        result.Context.Response.StatusCode.Should().Be(expectedStatusCode);
        result.MessageKey.Should().Be($"{code}Exception");
    }

    [Fact]
    public async Task InvokeAsync_WithRequestCulture_ShouldLocalizeInThatCulture()
    {
        // Arrange
        var localizer = new Mock<IMilvaLocalizer>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedValue(key, CultureInfo.CurrentUICulture.Name, true));

        // Act
        var result = await InvokeAsync(context =>
        {
            context.Features.Set<IRequestCultureFeature>(new RequestCultureFeature(new RequestCulture("tr-TR"), null));
            throw new MilvaUserFriendlyException("OutOfStock");
        }, localizer: localizer.Object);

        // Assert
        result.Message.Should().Be("tr-TR");
    }

    #endregion

    #region Mapping and writing

    [Fact]
    public async Task InvokeAsync_WithExceptionResolver_ShouldUseTheMapping()
    {
        // Act
        var result = await InvokeAsync(_ => throw new TimeoutException("database-detail"),
                                       o => o.ExceptionResolver = ex => ex is TimeoutException ? new ExceptionMapping(409, "Duplicate") : null,
                                       CreateLocalizer(("Duplicate", "Already exists.")));

        // Assert
        result.Context.Response.StatusCode.Should().Be(409);
        result.Message.Should().Be("Already exists.");
        result.Body.Should().NotContain("database-detail");
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task InvokeAsync_WithBadHttpRequestException_ShouldKeepItsStatusCode()
    {
        // Act
        var result = await InvokeAsync(_ => throw new BadHttpRequestException("server-limit-detail", 413));

        // Assert
        result.Context.Response.StatusCode.Should().Be(413);
        result.MessageKey.Should().Be("Failed");
        result.Body.Should().NotContain("server-limit-detail");
        result.Logger.Entries.Should().NotContain(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task InvokeAsync_WithResponseWriter_ShouldWriteWithIt()
    {
        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException("OutOfStock"),
                                       o => o.ResponseWriter = (context, response) => context.Response.WriteAsync($"{response.StatusCode}:{response.Messages[0].Key}"));

        // Assert
        result.Body.Should().Be("400:OutOfStock");
        result.Context.Response.StatusCode.Should().Be(400);
    }

    #endregion

    #region Cancellation and started responses

    [Fact]
    public async Task InvokeAsync_WhenClientAbortedTheRequest_ShouldNotLogAnError()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await InvokeAsync(context =>
        {
            context.RequestAborted = cancellation.Token;
            cancellation.Cancel();
            throw new TaskCanceledException();
        });

        // Assert
        result.Context.Response.StatusCode.Should().Be(499);
        result.Body.Should().BeEmpty();
        result.Logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Information);
    }

    [Fact]
    public async Task InvokeAsync_WithCancellationThatIsNotFromTheClient_ShouldReturn500()
    {
        // Act
        var result = await InvokeAsync(_ => throw new OperationCanceledException());

        // Assert
        result.Context.Response.StatusCode.Should().Be(500);
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task InvokeAsync_WhenResponseHasStarted_ShouldRethrowAndNotWrite()
    {
        // Arrange
        var body = new MemoryStream();
        var context = CreateContext(null, body);
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        context.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(body));
        var middleware = new MilvaExceptionHandlingMiddleware(_ => throw new InvalidOperationException("late"),
                                                              Options.Create(new ExceptionHandlingOptions()),
                                                              new ListLogger());

        // Act
        Func<Task> act = () => middleware.InvokeAsync(context);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("late");
        body.Length.Should().Be(0);
    }

    #endregion

    #region Masking

    [Fact]
    public async Task InvokeAsync_ShouldMaskSensitiveValuesInTheLog()
    {
        // Act
        var result = await InvokeAsync(context =>
        {
            context.Request.Method = "POST";
            context.Request.Path = "/account/reset/route-secret/confirm";
            context.Request.RouteValues["resetToken"] = "route-secret";
            context.Request.QueryString = new QueryString("?password=query-secret1&access_token=query-secret2&code=query-secret3"
                                                          + "&returnUrl=%2Fa%3Ftoken%3Dquery-secret4&page=2&countryCode=TR");
            context.Request.Headers.Authorization = "Bearer header-secret1";
            context.Request.Headers.Cookie = "session=header-secret2";
            context.Request.Headers["X-Api-Key"] = "header-secret3";
            context.Request.Headers["X-Custom"] = "header-secret4";
            context.Request.Headers.UserAgent = "test-agent";
            throw new InvalidOperationException();
        });

        // Assert
        var log = result.Logger.Entries.Single().Message;
        log.Should().NotContain("secret1").And.NotContain("secret2").And.NotContain("secret3").And.NotContain("secret4").And.NotContain("route-secret");
        log.Should().Contain("/account/reset/***/confirm").And.Contain("page=2").And.Contain("countryCode=TR")
                    .And.Contain("password=***").And.Contain("test-agent").And.Contain("Authorization");
    }

    #endregion

    #region Registration

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseMilvaExceptionHandling_ShouldHandleExceptionsOfTheFollowingMiddlewares(bool configure)
    {
        // Arrange
        var services = new ServiceCollection().AddLogging().AddOptions();

        if (configure)
            services.AddMilvaExceptionHandling(o => o.UnhandledExceptionFallbackMessage = "configured");

        using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        app.UseMilvaExceptionHandling();
        app.Run(_ => throw new InvalidOperationException());

        var context = CreateContext(null, new MemoryStream());
        context.RequestServices = provider;

        // Act
        await app.Build().Invoke(context);

        // Assert
        var body = ReadBody(context);
        context.Response.StatusCode.Should().Be(500);
        body.Should().Contain(configure ? "configured" : "An error occured while processing!");
    }

    #endregion

    private sealed record Result(DefaultHttpContext Context, string Body, ListLogger Logger)
    {
        public JsonElement Envelope => JsonDocument.Parse(Body).RootElement;

        public string MessageKey => Envelope.GetProperty("messages")[0].GetProperty("key").GetString();

        public string Message => Envelope.GetProperty("messages")[0].GetProperty("message").GetString();
    }

    private static async Task<Result> InvokeAsync(RequestDelegate next,
                                                  Action<ExceptionHandlingOptions> configure = null,
                                                  IMilvaLocalizer localizer = null)
    {
        var options = new ExceptionHandlingOptions();
        configure?.Invoke(options);
        var logger = new ListLogger();
        var context = CreateContext(localizer, new MemoryStream());
        var middleware = new MilvaExceptionHandlingMiddleware(next, Options.Create(options), logger);

        await middleware.InvokeAsync(context);

        return new Result(context, ReadBody(context), logger);
    }

    private static DefaultHttpContext CreateContext(IMilvaLocalizer localizer, Stream body)
    {
        var services = new ServiceCollection().AddLogging();

        if (localizer != null)
            services.AddSingleton(localizer);

        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Response.Body = body;

        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;

        return new StreamReader(context.Response.Body).ReadToEnd();
    }

    private static IMilvaLocalizer CreateLocalizer(params (string Key, string Value)[] resources)
    {
        var localizer = new Mock<IMilvaLocalizer>();

        localizer.Setup(l => l[It.IsAny<string>()])
                 .Returns((string key) => Find(key, []));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()])
                 .Returns((string key, object[] arguments) => Find(key, arguments));

        return localizer.Object;

        LocalizedValue Find(string key, object[] arguments)
        {
            var value = resources.FirstOrDefault(r => r.Key == key).Value;

            return value == null ? new LocalizedValue(key, key, false) : new LocalizedValue(key, string.Format(value, arguments), true);
        }
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class ListLogger : ILogger<MilvaExceptionHandlingMiddleware>
    {
        public List<(LogLevel Level, string Message, Exception Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception), exception));
    }
}
