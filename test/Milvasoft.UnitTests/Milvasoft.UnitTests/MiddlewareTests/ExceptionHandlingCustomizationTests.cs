using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Middlewares.ExceptionHandling;
using Milvasoft.Types.Classes;
using Moq;
using System.Data.Common;
using System.Text.Json;

namespace Milvasoft.UnitTests.MiddlewareTests;

/// <summary>
/// Settings that adapt the middleware to an application with its own error contract. <see cref="ApplicationContract"/> is such a
/// configuration: status codes from message keys, database errors, own log entry, messages without a key.
/// </summary>
[Trait("Middlewares Unit Tests", "Milvasoft.Middlewares exception handling customization unit tests.")]
public class ExceptionHandlingCustomizationTests
{
    #region Defaults

    [Fact]
    public void Options_ShouldKeepTheStrictDefaults()
    {
        // Act
        var options = new ExceptionHandlingOptions();

        // Assert
        options.ContextExceptionResolver.Should().BeNull();
        options.LogWriter.Should().BeNull();
        options.LogUnlistedHeaders.Should().BeFalse();
        options.ResponseCacheControl.Should().Be("no-store");
        options.HandleClientAbortAsError.Should().BeFalse();
        options.RethrowWhenResponseStarted.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_WithMappingWithoutMessageType_ShouldDeriveTheTypeFromTheStatusCode()
    {
        // Act
        var conflict = await InvokeAsync(_ => throw new TimeoutException(), o => o.ExceptionResolver = _ => new ExceptionMapping(409, "Conflict"));
        var failure = await InvokeAsync(_ => throw new TimeoutException(), o => o.ExceptionResolver = _ => new ExceptionMapping(500, "Failure"));

        // Assert
        conflict.MessageType.Should().Be(MessageType.Warning);
        failure.MessageType.Should().Be(MessageType.Error);
    }

    #endregion

    #region Single settings

    [Fact]
    public async Task InvokeAsync_WithContextExceptionResolver_ShouldCallItBeforeTheExceptionResolver()
    {
        // Arrange
        static void Configure(ExceptionHandlingOptions options)
        {
            options.ContextExceptionResolver = (context, _) => context.Request.Path == "/first" ? new ExceptionMapping(409, "First") : null;
            options.ExceptionResolver = _ => new ExceptionMapping(422, "Second");
        }

        // Act
        var first = await InvokeAsync(_ => throw new TimeoutException(), Configure, c => c.Request.Path = "/first");
        var second = await InvokeAsync(_ => throw new TimeoutException(), Configure, c => c.Request.Path = "/second");

        // Assert
        first.StatusCode.Should().Be(409);
        first.Message.Should().Be("First");
        second.StatusCode.Should().Be(422);
        second.Message.Should().Be("Second");
    }

    [Fact]
    public async Task InvokeAsync_WhenLogWriterThrows_ShouldWriteTheDefaultEntryAndTheResponse()
    {
        // Act
        var result = await InvokeAsync(_ => throw new InvalidOperationException("boom"), o => o.LogWriter = _ => throw new FormatException());

        // Assert
        result.StatusCode.Should().Be(500);
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error && e.Message.Contains("Request failed with status code 500"));
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task InvokeAsync_WithLogUnlistedHeaders_ShouldStillMaskSensitiveNames()
    {
        // Act
        var result = await InvokeAsync(_ => throw new InvalidOperationException(), o => o.LogUnlistedHeaders = true, context =>
        {
            context.Request.Headers.Authorization = "Bearer header-secret1";
            context.Request.Headers["X-Api-Key"] = "header-secret2";
            context.Request.Headers["X-Client"] = "unit-test";
        });

        // Assert
        var log = result.Logger.Entries.Single().Message;
        log.Should().Contain("unit-test").And.NotContain("header-secret");
    }

    [Theory]
    [InlineData("no-store", "no-store")]
    [InlineData("private, no-cache", "private, no-cache")]
    [InlineData(null, "public, max-age=60")]
    public async Task InvokeAsync_WithResponseCacheControl_ShouldSetOrKeepTheHeader(string configured, string expected)
    {
        // Act
        var result = await InvokeAsync(context =>
        {
            context.Response.Headers.CacheControl = "public, max-age=60";
            throw new InvalidOperationException();
        }, o => o.ResponseCacheControl = configured);

        // Assert
        result.Context.Response.Headers.CacheControl.ToString().Should().Be(expected);
    }

    #endregion

    #region Application contract

    [Theory]
    [InlineData("Forbidden", 403)]
    [InlineData("UserNotFound", 404)]
    [InlineData("SomeBusinessRule", 400)]
    public async Task ApplicationContract_WithUserFriendlyException_ShouldTakeTheStatusCodeFromTheMessageKey(string key, int expectedStatusCode)
    {
        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException(key), ApplicationContract);

        // Assert
        result.StatusCode.Should().Be(expectedStatusCode);
        result.Envelope.GetProperty("statusCode").GetInt32().Should().Be(expectedStatusCode);
        result.Envelope.GetProperty("isSuccess").GetBoolean().Should().BeFalse();
        result.Message.Should().Be(key);
        result.MessageKey.Should().BeEmpty();
        result.MessageType.Should().Be(MessageType.Warning);
        result.Context.Items.Should().ContainKey(nameof(Exception));
        result.Logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task ApplicationContract_WithExceptionObjects_ShouldFormatThemIntoTheMessage()
    {
        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException("MaxLengthReached", new object[] { "Title", 200 }), ApplicationContract);

        // Assert
        result.Message.Should().Be("MaxLengthReached|Title,200");
    }

    [Theory]
    [InlineData(401, "whatever", "Unauthorized")]
    [InlineData(403, "whatever", "Forbidden")]
    [InlineData(403, "~Locked", "Locked")]
    [InlineData(419, "ignored", "SessionTimeout")]
    [InlineData(503, "IdempotencyStoreUnavailable", "IdempotencyStoreUnavailable")]
    public async Task ApplicationContract_WithPresetStatusCode_ShouldKeepItAndChooseTheKey(int presetStatusCode, string exceptionMessage, string expectedMessage)
    {
        // Act
        var result = await InvokeAsync(_ => throw new MilvaUserFriendlyException(exceptionMessage), ApplicationContract, c => c.Response.StatusCode = presetStatusCode);

        // Assert
        result.StatusCode.Should().Be(presetStatusCode);
        result.Envelope.GetProperty("statusCode").GetInt32().Should().Be(presetStatusCode);
        result.Message.Should().Be(expectedMessage);
    }

    [Theory]
    [InlineData("23505", "db error", 409, "DuplicateData")]
    [InlineData("23503", "db error", 409, "DatabaseError")]
    [InlineData("P0001", "Seed records cannot be modified", 409, "DefaultValueCannotModify")]
    [InlineData("42P01", "db error", 500, "DatabaseError")]
    public async Task ApplicationContract_WithDatabaseException_ShouldMapTheSqlState(string sqlState, string message, int expectedStatusCode, string expectedKey)
    {
        // Act
        var direct = await InvokeAsync(_ => throw new FakeDbException(message, sqlState), ApplicationContract);
        var wrapped = await InvokeAsync(_ => throw new InvalidOperationException("outer", new FakeDbException(message, sqlState)), ApplicationContract);

        // Assert
        foreach (var result in new[] { direct, wrapped })
        {
            result.StatusCode.Should().Be(expectedStatusCode);
            result.Message.Should().Be(expectedKey);
            result.MessageType.Should().Be(MessageType.Warning);
            result.Logger.Entries.Should().HaveCount(expectedStatusCode == 500 ? 1 : 0);
        }
    }

    [Fact]
    public async Task ApplicationContract_WithUnhandledException_ShouldWriteItsOwnLogEntryWithMaskedHeaders()
    {
        // Act
        var result = await InvokeAsync(_ => throw new InvalidOperationException("boom"), ApplicationContract, context =>
        {
            context.Request.Method = "POST";
            context.Request.Path = "/api/v1.0/Users";
            context.Request.Headers.Authorization = "Bearer super-secret-token";
            context.Request.Headers["proxy-authorization"] = "super-secret-token";
            context.Request.Headers.Cookie = "session=abc123";
            context.Request.Headers.SetCookie = "session=abc123";
            context.Request.Headers["X-Client"] = "unit-test";
            context.Request.Headers.Accept = new StringValues(["a", "b"]);
        });

        // Assert
        result.StatusCode.Should().Be(500);
        result.Message.Should().Be("UnhandledException");
        result.MessageType.Should().Be(MessageType.Error);

        var entry = result.Logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Exception.Should().BeNull();
        entry.Message.Should().StartWith("Exception : boom POST/api/v1.0/Users")
                              .And.Contain("[X-Client, unit-test]").And.Contain("[Accept, a,b]")
                              .And.Contain("[Authorization, ***]").And.Contain("[proxy-authorization, ***]").And.Contain("[Cookie, ***]").And.Contain("[Set-Cookie, ***]")
                              .And.NotContain("super-secret-token").And.NotContain("abc123");
    }

    [Fact]
    public async Task ApplicationContract_WhenClientAbortedTheRequest_ShouldHandleItLikeEveryOtherException()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var result = await InvokeAsync(_ => throw new OperationCanceledException(), ApplicationContract, c => c.RequestAborted = cancellation.Token);

        // Assert: the body is not written because the connection is closed.
        result.StatusCode.Should().Be(500);
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task ApplicationContract_ShouldNotSetCacheControl()
    {
        // Act
        var result = await InvokeAsync(_ => throw new InvalidOperationException(), ApplicationContract);

        // Assert
        result.Context.Response.Headers.CacheControl.Should().BeEmpty();
    }

    [Fact]
    public async Task ApplicationContract_WhenResponseHasStarted_ShouldEndWithoutWriting()
    {
        // Act
        var result = await InvokeAsync(_ => throw new InvalidOperationException("late"), ApplicationContract, c =>
        {
            c.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
            c.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(new MemoryStream()));
        });

        // Assert
        result.Body.Should().BeEmpty();
        result.Logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    // The same configuration is documented in docs/ai/middlewares.md.
    private static void ApplicationContract(ExceptionHandlingOptions options)
    {
        options.ContextExceptionResolver = Resolve;
        options.UnhandledExceptionFallbackMessage = options.UnhandledExceptionMessageKey;
        options.HandleClientAbortAsError = true;
        options.RethrowWhenResponseStarted = false;
        options.ResponseCacheControl = null;

        // The key of the messages stays empty.
        options.ResponseWriter = (context, response) =>
        {
            response.Messages.ForEach(m => m.Key = string.Empty);

            return context.Response.WriteAsJsonAsync(response);
        };

        options.LogUnlistedHeaders = true;
        options.SensitiveNameFragments.Clear();
        options.SensitiveNames.Clear();
        options.SensitiveNames.UnionWith(["Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie"]);
        options.LogWriter = log =>
        {
            if (log.Exception is MilvaUserFriendlyException || log.Mapping.StatusCode < 500)
                return;

            var exception = FindDbException(log.Exception) ?? log.Exception;

            log.Logger.LogError("Exception : {Message} {Method}{Path}{Headers}{Exception}",
                                exception.Message,
                                log.HttpContext.Request.Method,
                                log.HttpContext.Request.Path,
                                log.Headers,
                                exception.ToString());
        };
    }

    private static ExceptionMapping Resolve(HttpContext context, Exception exception)
    {
        context.Items[nameof(Exception)] = exception;

        if (exception is MilvaUserFriendlyException)
        {
            var custom = exception.Message.StartsWith('~') ? exception.Message.Trim('~') : null;

            return context.Response.StatusCode switch
            {
                401 => new ExceptionMapping(401, custom ?? "Unauthorized"),
                403 => new ExceptionMapping(403, custom ?? "Forbidden"),
                419 => new ExceptionMapping(419, "SessionTimeout"),
                // Set by the other parts of the package, for example 503 when a store cannot be reached.
                >= 400 and var statusCode => new ExceptionMapping(statusCode, exception.Message),
                _ => new ExceptionMapping(StatusCodeOf(exception.Message), exception.Message)
                {
                    MessageArguments = ((MilvaUserFriendlyException)exception).ExceptionObject
                }
            };
        }

        return FindDbException(exception) switch
        {
            null => null,
            { SqlState: "P0001" } seed when seed.Message.Contains("Seed records cannot be") => new ExceptionMapping(409, "DefaultValueCannotModify"),
            { SqlState: "23505" } => new ExceptionMapping(409, "DuplicateData"),
            { SqlState: "23503" } => new ExceptionMapping(409, "DatabaseError"),
            _ => new ExceptionMapping(500, "DatabaseError") { MessageType = MessageType.Warning }
        };
    }

    private static DbException FindDbException(Exception exception) => exception as DbException ?? exception.InnerException as DbException;

    private static int StatusCodeOf(string messageKey) => messageKey switch
    {
        "Forbidden" => 403,
        "UserNotFound" => 404,
        _ => 400
    };

    #endregion

    private sealed record Result(DefaultHttpContext Context, string Body, ListLogger Logger)
    {
        public int StatusCode => Context.Response.StatusCode;

        public JsonElement Envelope => JsonDocument.Parse(Body).RootElement;

        public string MessageKey => First.GetProperty("key").GetString();

        public string Message => First.GetProperty("message").GetString();

        public MessageType MessageType => (MessageType)First.GetProperty("type").GetInt32();

        private JsonElement First => Envelope.GetProperty("messages")[0];
    }

    private static async Task<Result> InvokeAsync(RequestDelegate next, Action<ExceptionHandlingOptions> configure, Action<DefaultHttpContext> arrange = null)
    {
        var options = new ExceptionHandlingOptions();
        configure(options);

        var body = new MemoryStream();
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddSingleton(CreateLocalizer()).BuildServiceProvider()
        };
        context.Response.Body = body;
        arrange?.Invoke(context);

        var logger = new ListLogger();

        await new MilvaExceptionHandlingMiddleware(next, Options.Create(options), logger).InvokeAsync(context);

        return new Result(context, System.Text.Encoding.UTF8.GetString(body.ToArray()), logger);
    }

    // Returns the key itself, with the arguments when there are any.
    private static IMilvaLocalizer CreateLocalizer()
    {
        var localizer = new Mock<IMilvaLocalizer>();

        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedValue(key, key));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()])
                 .Returns((string key, object[] arguments) => new LocalizedValue(key, $"{key}|{string.Join(',', arguments)}"));

        return localizer.Object;
    }

    private sealed class FakeDbException(string message, string sqlState) : DbException(message)
    {
        public override string SqlState => sqlState;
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
