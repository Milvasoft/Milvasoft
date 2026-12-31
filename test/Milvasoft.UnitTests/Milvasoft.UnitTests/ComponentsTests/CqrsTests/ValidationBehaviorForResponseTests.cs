using FluentAssertions;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Components.CQRS.Command;
using Milvasoft.Components.CQRS.Query;
using Milvasoft.Components.CQRS.Validation;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Components.Rest.Request;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;
using Milvasoft.Interception.Interceptors.Response;
using Milvasoft.Types.Classes;
using Milvasoft.Types.Structs;
using Moq;

namespace Milvasoft.UnitTests.ComponentsTests.CqrsTests;

[Trait("CQRS Components Unit Tests", "Milvasoft.Components.CQRS.Validation project unit tests.")]
public class ValidationBehaviorForResponseTests
{
    [Fact]
    public async Task Send_WithValidRequest_ShouldCallTheHandler()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var response = await SendAsync(provider, new SaveItemCommand("pen", 1));

        // Assert
        response.IsSuccess.Should().BeTrue();
        response.Data.Should().Be(1);
        provider.GetRequiredService<HandlerCalls>().Count.Should().Be(1);
    }

    [Fact]
    public async Task Send_WithInvalidRequest_ShouldReturnErrorsWithoutCallingTheHandler()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var response = await SendAsync(provider, new SaveItemCommand("", 0));

        // Assert
        response.IsSuccess.Should().BeFalse();
        response.StatusCode.Should().Be(400);
        response.Messages.Select(m => (m.Key, m.Message, m.Type)).Should().BeEquivalentTo(new[]
        {
            ("Name", "NameRequired", MessageType.Validation),
            ("Quantity", "QuantityInvalid", MessageType.Validation)
        });
        provider.GetRequiredService<HandlerCalls>().Count.Should().Be(0);
    }

    [Fact]
    public async Task Send_WithInvalidRequest_ShouldSupportEveryEnvelopeType()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var plain = await SendAsync(provider, new PlainCommand(""));
        var list = await SendAsync(provider, new ListQuery { Name = "" });
        var cursorList = await SendAsync(provider, new CursorListQuery(""));

        // Assert
        foreach (var response in new Response[] { plain, list, cursorList })
        {
            response.IsSuccess.Should().BeFalse();
            response.StatusCode.Should().Be(400);
            response.Messages.Should().ContainSingle(m => m.Key == "Name" && m.Message == "NameRequired" && m.Type == MessageType.Validation);
        }
    }

    [Fact]
    public async Task Send_WithInvalidRequestAndOtherResponseType_ShouldThrowUserFriendlyException()
    {
        // Arrange
        await using var provider = BuildProvider(new Dictionary<string, string> { ["NameRequired"] = "Name is required." });

        // Act
        var act = () => SendAsync(provider, new TextRequest(""));

        // Assert
        var exception = (await act.Should().ThrowAsync<MilvaUserFriendlyException>().WithMessage("Name is required.")).Which;

        exception.UseLocalizerKey.Should().BeFalse();
    }

    [Fact]
    public async Task Send_WithInvalidRequestAndOtherResponseTypeWithoutLocalizer_ShouldKeepTheMessageAsKey()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var act = () => SendAsync(provider, new TextRequest(""));

        // Assert
        var exception = (await act.Should().ThrowAsync<MilvaUserFriendlyException>().WithMessage("NameRequired")).Which;

        exception.UseLocalizerKey.Should().BeTrue();
    }

    [Fact]
    public async Task Send_WithLocalizer_ShouldTranslateOnlyKnownMessages()
    {
        // Arrange
        await using var provider = BuildProvider(new Dictionary<string, string> { ["NameRequired"] = "Name is required." });

        // Act
        var response = await SendAsync(provider, new SaveItemCommand("", 0));
        var plain = await SendAsync(provider, new PlainCommand(""));

        // Assert
        response.Messages.Select(m => m.Message).Should().BeEquivalentTo("Name is required.", "QuantityInvalid");
        plain.Messages.Should().ContainSingle().Which.Message.Should().Be("Name is required.");
    }

    [Fact]
    public async Task Send_WithPropertyPaths_ShouldUseThePathAsMessageKey()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var response = await SendAsync(provider, new KeyCommand(new UpdateProperty<string>(""), [new KeyLine(0)]));

        // Assert
        response.Messages.Select(m => m.Key).Should().BeEquivalentTo("Title", "Lines[0].Quantity", "Validation");
    }

    [Fact]
    public async Task Handle_WithSameErrorFromTwoValidators_ShouldReturnItOnce()
    {
        // Arrange
        await using var provider = new ServiceCollection().BuildServiceProvider();
        var behavior = new ValidationBehaviorForResponse<PlainCommand, Response>([new PlainCommandValidator(), new PlainCommandValidator()], provider);

        // Act
        var response = await behavior.Handle(new PlainCommand(""), _ => Task.FromResult(Response.Success()), TestContext.Current.CancellationToken);

        // Assert
        response.Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_WithAsyncValidators_ShouldRunThemOneByOneWithTheCancellationToken()
    {
        // Arrange
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var provider = new ServiceCollection().BuildServiceProvider();
        var probe = new ConcurrencyProbe();
        var behavior = new ValidationBehaviorForResponse<PlainCommand, Response>([new ProbeValidator(probe), new ProbeValidator(probe)], provider);
        CancellationToken nextToken = default;

        // Act
        var response = await behavior.Handle(new PlainCommand("pen"), token =>
        {
            nextToken = token;
            return Task.FromResult(Response.Success());
        }, cancellation.Token);

        // Assert
        response.IsSuccess.Should().BeTrue();
        probe.MaxRunning.Should().Be(1);
        probe.Tokens.Should().HaveCount(2).And.OnlyContain(token => token == cancellation.Token);
        nextToken.Should().Be(cancellation.Token);
    }

    [Fact]
    public async Task Send_WithRequestWithoutResponse_ShouldSkipTheBehavior()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new VoidRequest(), TestContext.Current.CancellationToken);

        // Assert
        provider.GetRequiredService<HandlerCalls>().Count.Should().Be(1);
    }

    [Fact]
    public void AddMilvaValidation_WhenCalledTwice_ShouldNotRegisterAnythingTwice()
    {
        // Arrange
        var services = new ServiceCollection();
        var assembly = typeof(ValidationBehaviorForResponseTests).Assembly;

        // Act
        services.AddMilvaValidation(assembly, assembly);
        services.AddMilvaValidation(assembly);

        // Assert
        services.Where(d => d.ServiceType == typeof(IPipelineBehavior<,>)).Should().ContainSingle();
        services.Where(d => d.ServiceType == typeof(IValidator<PlainCommand>)).Should().ContainSingle()
                .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
        services.Where(d => d.ServiceType == typeof(PlainCommandValidator)).Should().ContainSingle();
    }

    [Fact]
    public void AddMilvaValidation_WithoutAssemblies_ShouldRegisterOnlyTheBehavior()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddMilvaValidation();

        // Assert
        services.Should().ContainSingle().Which.ImplementationType.Should().Be(typeof(ValidationBehaviorForResponse<,>));
    }

    #region Options

    [Fact]
    public async Task Send_WithDefaultOptions_ShouldWriteKeysAndNoMetadata()
    {
        // Arrange
        await using var provider = BuildProvider(configure: _ => { });

        // Act
        var response = await SendAsync(provider, new SaveItemCommand("", 0));

        // Assert
        response.Messages.Select(m => m.Key).Should().BeEquivalentTo("Name", "Quantity");
        response.Metadatas.Should().BeNull();
    }

    [Fact]
    public async Task Send_WithLeaveMessageKeysEmpty_ShouldReturnEachMessageOnceWithoutKey()
    {
        // Arrange
        await using var provider = BuildProvider(new Dictionary<string, string> { ["NameRequired"] = "Name is required." }, o => o.LeaveMessageKeysEmpty = true);

        // Act
        var response = await SendAsync(provider, new SaveItemCommand("", 0));
        var sameMessages = await SendAsync(provider, new KeyCommand(new UpdateProperty<string>("title"), [new KeyLine(0), new KeyLine(0)]));

        // Assert
        response.IsSuccess.Should().BeFalse();
        response.StatusCode.Should().Be(400);
        response.Messages.Select(m => (m.Key, m.Message, m.Type)).Should().BeEquivalentTo(new[]
        {
            ("", "Name is required.", MessageType.Validation),
            ("", "QuantityInvalid", MessageType.Validation)
        });
        sameMessages.Messages.Select(m => m.Message).Should().BeEquivalentTo("QuantityInvalid", "CommandInvalid");
    }

    [Fact]
    public async Task Send_WithMetadataGenerator_ShouldGenerateTheMetadataOfResponsesWithData()
    {
        // Arrange
        await using var provider = BuildProvider(configure: o => o.MetadataGenerator = (services, response) => new ResponseMetadataGenerator(services).GenerateMetadataAsync(response));

        // Act
        var typed = await SendAsync(provider, new SaveItemCommand("", 0));
        var list = await SendAsync(provider, new ListQuery { Name = "" });
        var plain = await SendAsync(provider, new PlainCommand(""));

        // Assert
        typed.Metadatas.Should().ContainSingle().Which.Type.Should().Be("System.Int32");
        list.Metadatas.Should().ContainSingle();
        plain.StatusCode.Should().Be(400);
    }

    #endregion

    private static ServiceProvider BuildProvider(Dictionary<string, string> resources = null, Action<ValidationBehaviorOptions> configure = null)
    {
        var assembly = typeof(ValidationBehaviorForResponseTests).Assembly;

        var services = new ServiceCollection();

        if (configure != null)
            services.Configure(configure);

        services.AddSingleton<HandlerCalls>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddMilvaValidation(assembly);

        if (resources != null)
        {
            var localizer = new Mock<IMilvaLocalizer>();

            localizer.Setup(l => l[It.IsAny<string>()])
                     .Returns((string key) => new LocalizedValue(key, resources.GetValueOrDefault(key, key), resources.ContainsKey(key)));

            services.AddSingleton(localizer.Object);
        }

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static async Task<TResponse> SendAsync<TResponse>(ServiceProvider provider, IRequest<TResponse> request)
    {
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(request, TestContext.Current.CancellationToken);
    }

    #region Fixture

    public sealed class HandlerCalls
    {
        public int Count { get; set; }
    }

    public record SaveItemCommand(string Name, int Quantity) : ICommand<int>;

    public sealed class SaveItemCommandHandler(HandlerCalls calls) : ICommandHandler<SaveItemCommand, int>
    {
        public Task<Response<int>> Handle(SaveItemCommand request, CancellationToken cancellationToken) => Task.FromResult(Response<int>.Success(++calls.Count));
    }

    public sealed class SaveItemNameValidator : AbstractValidator<SaveItemCommand>
    {
        public SaveItemNameValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("NameRequired");
    }

    public sealed class SaveItemQuantityValidator : AbstractValidator<SaveItemCommand>
    {
        public SaveItemQuantityValidator() => RuleFor(c => c.Quantity).GreaterThan(0).WithMessage("QuantityInvalid");
    }

    public record PlainCommand(string Name) : ICommand;

    public sealed class PlainCommandHandler : ICommandHandler<PlainCommand>
    {
        public Task<Response> Handle(PlainCommand request, CancellationToken cancellationToken) => Task.FromResult(Response.Success());
    }

    public sealed class PlainCommandValidator : AbstractValidator<PlainCommand>
    {
        public PlainCommandValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("NameRequired");
    }

    public record ListQuery : ListRequest, IListRequestQuery<string>
    {
        public string Name { get; set; }
    }

    public sealed class ListQueryHandler : IListQueryHandler<ListQuery, string>
    {
        public Task<ListResponse<string>> Handle(ListQuery request, CancellationToken cancellationToken) => Task.FromResult(ListResponse<string>.Success([]));
    }

    public sealed class ListQueryValidator : AbstractValidator<ListQuery>
    {
        public ListQueryValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("NameRequired");
    }

    public record CursorListQuery(string Name) : IRequest<CursorListResponse<string>>;

    public sealed class CursorListQueryHandler : IRequestHandler<CursorListQuery, CursorListResponse<string>>
    {
        public Task<CursorListResponse<string>> Handle(CursorListQuery request, CancellationToken cancellationToken) => Task.FromResult(new CursorListResponse<string>());
    }

    public sealed class CursorListQueryValidator : AbstractValidator<CursorListQuery>
    {
        public CursorListQueryValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("NameRequired");
    }

    public record TextRequest(string Name) : IRequest<string>;

    public sealed class TextRequestHandler : IRequestHandler<TextRequest, string>
    {
        public Task<string> Handle(TextRequest request, CancellationToken cancellationToken) => Task.FromResult(request.Name);
    }

    public sealed class TextRequestValidator : AbstractValidator<TextRequest>
    {
        public TextRequestValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("NameRequired");
    }

    public record KeyLine(int Quantity);

    public record KeyCommand(UpdateProperty<string> Title, List<KeyLine> Lines) : ICommand;

    public sealed class KeyCommandHandler : ICommandHandler<KeyCommand>
    {
        public Task<Response> Handle(KeyCommand request, CancellationToken cancellationToken) => Task.FromResult(Response.Success());
    }

    public sealed class KeyCommandValidator : AbstractValidator<KeyCommand>
    {
        public KeyCommandValidator()
        {
            RuleFor(c => c.Title.Value).NotEmpty().WithMessage("TitleRequired");
            RuleForEach(c => c.Lines).ChildRules(line => line.RuleFor(l => l.Quantity).GreaterThan(0).WithMessage("QuantityInvalid"));
            RuleFor(c => c).Must(_ => false).WithMessage("CommandInvalid");
        }
    }

    public record VoidRequest : IRequest;

    public sealed class VoidRequestHandler(HandlerCalls calls) : IRequestHandler<VoidRequest>
    {
        public Task Handle(VoidRequest request, CancellationToken cancellationToken)
        {
            calls.Count++;

            return Task.CompletedTask;
        }
    }

    public sealed class ConcurrencyProbe
    {
        private int _running;

        public int MaxRunning { get; private set; }
        public List<CancellationToken> Tokens { get; } = [];

        public async Task<bool> RunAsync(CancellationToken cancellationToken)
        {
            Tokens.Add(cancellationToken);
            MaxRunning = Math.Max(MaxRunning, Interlocked.Increment(ref _running));

            await Task.Delay(20, cancellationToken);

            Interlocked.Decrement(ref _running);

            return true;
        }
    }

    private sealed class ProbeValidator : AbstractValidator<PlainCommand>
    {
        public ProbeValidator(ConcurrencyProbe probe) => RuleFor(c => c.Name).MustAsync((_, token) => probe.RunAsync(token));
    }

    #endregion
}
