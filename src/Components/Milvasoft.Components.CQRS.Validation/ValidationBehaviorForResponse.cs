using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Core.Exceptions;

namespace Milvasoft.Components.CQRS.Validation;

/// <summary>
/// MediatR pipeline behavior that runs the FluentValidation validators of a request before its handler.
/// When validation fails the handler is not called and the errors are returned in the response envelope with status code 400.
/// </summary>
/// <remarks>
/// <para>
/// Every response type that derives from <see cref="Response"/> and has a parameterless constructor is supported:
/// <see cref="Response"/>, <see cref="Response{T}"/>, <see cref="ListResponse{T}"/> and <see cref="CursorListResponse{T}"/>.
/// For other response types a <see cref="MilvaUserFriendlyException"/> with the first error is thrown.
/// </para>
/// <para>
/// Error messages are looked up in <see cref="IMilvaLocalizer"/> when it is registered, so a validator can give a resource key as message.
/// </para>
/// </remarks>
/// <typeparam name="TRequest">Type of the request.</typeparam>
/// <typeparam name="TResponse">Type of the response.</typeparam>
/// <param name="validators">Validators of the request.</param>
/// <param name="serviceProvider">Used to find the optional <see cref="IMilvaLocalizer"/> and <see cref="ValidationBehaviorOptions"/>.</param>
public sealed class ValidationBehaviorForResponse<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators, IServiceProvider serviceProvider) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : class
{
    private const string _defaultMessageKey = "Validation";
    private const string _updatePropertyValueSuffix = ".Value";
    private static readonly bool _isEnvelope = typeof(Response).IsAssignableFrom(typeof(TResponse))
                                               && !typeof(TResponse).IsAbstract
                                               && typeof(TResponse).GetConstructor(Type.EmptyTypes) != null;

    private readonly IEnumerable<IValidator<TRequest>> _validators = validators;
    private readonly IServiceProvider _serviceProvider = serviceProvider;

    /// <summary>
    /// Validates the request and calls the next step when there is no error.
    /// </summary>
    /// <param name="request">Request to validate.</param>
    /// <param name="next">Next step of the pipeline.</param>
    /// <param name="cancellationToken">Cancellation token, also passed to the validators.</param>
    /// <returns>Response of the next step, or a failed response with the validation errors.</returns>
    /// <exception cref="MilvaUserFriendlyException">Thrown when validation fails and <typeparamref name="TResponse"/> is not a response envelope.</exception>
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var failures = await ValidateAsync(request, cancellationToken);

        if (failures.Count == 0)
            return await next(cancellationToken);

        var options = _serviceProvider.GetService<IOptions<ValidationBehaviorOptions>>()?.Value;
        var response = CreateFailureResponse(failures, options);

        if (options?.MetadataGenerator != null && response is IHasMetadata hasMetadata)
            await options.MetadataGenerator(_serviceProvider, hasMetadata);

        return response;
    }

    /// <summary>
    /// Runs the validators one after another. Validators of a scope can share services that do not allow parallel use, such as a DbContext.
    /// </summary>
    private async Task<List<ValidationFailure>> ValidateAsync(TRequest request, CancellationToken cancellationToken)
    {
        List<ValidationFailure> failures = [];

        foreach (var validator in _validators)
        {
            var result = await validator.ValidateAsync(new ValidationContext<TRequest>(request), cancellationToken);

            failures.AddRange(result.Errors);
        }

        return failures;
    }

    private TResponse CreateFailureResponse(List<ValidationFailure> failures, ValidationBehaviorOptions options)
    {
        var localizer = _serviceProvider.GetService<IMilvaLocalizer>();
        var leaveKeysEmpty = options?.LeaveMessageKeysEmpty == true;

        if (!_isEnvelope)
            throw new MilvaUserFriendlyException(Translate(localizer, failures[0].ErrorMessage), useLocalizerKey: localizer == null);

        var instance = Activator.CreateInstance<TResponse>();

        var response = (Response)(object)instance;

        response.IsSuccess = false;
        response.StatusCode = StatusCodes.Status400BadRequest;
        response.Messages ??= [];

        foreach (var (key, message) in failures.Select(f => (leaveKeysEmpty ? string.Empty : GetMessageKey(f), Translate(localizer, f.ErrorMessage))).Distinct())
            response.AddMessage(key, message, MessageType.Validation);

        return instance;
    }

    /// <summary>
    /// Path of the validated property, so that a client can show the message next to its field. The ".Value" of an update property is dropped.
    /// </summary>
    private static string GetMessageKey(ValidationFailure failure)
    {
        var propertyName = failure.PropertyName;

        if (string.IsNullOrWhiteSpace(propertyName))
            return _defaultMessageKey;

        return propertyName.EndsWith(_updatePropertyValueSuffix, StringComparison.Ordinal) ? propertyName[..^_updatePropertyValueSuffix.Length] : propertyName;
    }

    private static string Translate(IMilvaLocalizer localizer, string message)
    {
        if (localizer == null || string.IsNullOrEmpty(message))
            return message;

        var localized = localizer[message];

        return localized?.ResourceFound == true ? localized.Value : message;
    }
}
