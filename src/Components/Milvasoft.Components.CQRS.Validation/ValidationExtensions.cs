using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Reflection;

namespace Milvasoft.Components.CQRS.Validation;

/// <summary>
/// Registration of the validation pipeline behavior.
/// </summary>
public static class ValidationExtensions
{
    /// <summary>
    /// Registers <see cref="ValidationBehaviorForResponse{TRequest, TResponse}"/> as MediatR pipeline behavior and the public validators in the <paramref name="assemblies"/> as scoped services.
    /// Calling it more than once does not register anything twice.
    /// </summary>
    /// <remarks>
    /// MediatR itself is not registered. Pipeline behaviors run in registration order.
    /// </remarks>
    /// <param name="services">Service collection.</param>
    /// <param name="assemblies">Assemblies that contain the validators. When empty, only the behavior is registered.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaValidation(this IServiceCollection services, params Assembly[] assemblies)
    {
        foreach (var validator in AssemblyScanner.FindValidatorsInAssemblies(assemblies ?? []))
        {
            services.TryAddEnumerable(ServiceDescriptor.Scoped(validator.InterfaceType, validator.ValidatorType));

            services.TryAddScoped(validator.ValidatorType);
        }

        services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(IPipelineBehavior<,>), typeof(ValidationBehaviorForResponse<,>)));

        return services;
    }
}
