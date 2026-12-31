using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Milvasoft.Attributes.Annotations;
using Milvasoft.Components.Rest.OptionsDataFetcher.EnumValueFetcher;
using System.Reflection;

namespace Milvasoft.Components.Rest.LinkedWithFormatters;

/// <summary>
/// Registration of the <see cref="ILinkedWithFormatter"/> and <see cref="IOptionsDataFetcher"/> implementations of this package.
/// </summary>
public static class FormatterServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="YesNoFormatter"/> and an <see cref="EnumFormatter{TEnum}"/> for every public enum in the <paramref name="assemblies"/> as keyed scoped services.
    /// </summary>
    /// <remarks>
    /// The key of an enum is "Enum.{enum type name}". A key that is already registered is not changed, so for enums with the same name the first one is used.
    /// </remarks>
    /// <param name="services">Service collection.</param>
    /// <param name="assemblies">Assemblies that contain the enums.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaLinkedWithFormatters(this IServiceCollection services, params Assembly[] assemblies)
    {
        services.TryAddKeyedScoped<ILinkedWithFormatter, YesNoFormatter>(YesNoFormatter.FormatterName);

        var enumTypes = (assemblies ?? []).SelectMany(assembly => assembly.GetExportedTypes())
                                          .Where(type => type.IsEnum && !type.ContainsGenericParameters);

        foreach (var enumType in enumTypes)
            services.TryAddKeyedScoped(typeof(ILinkedWithFormatter),
                                       $"{EnumFormatter<Enum>.FormatterName}.{enumType.Name}",
                                       typeof(EnumFormatter<>).MakeGenericType(enumType));

        return services;
    }

    /// <summary>
    /// Registers the formatters like <see cref="AddMilvaLinkedWithFormatters(IServiceCollection, Assembly[])"/> and sets the texts of <see cref="YesNoFormatter"/>.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configureYesNo">Sets the resource keys or texts of <see cref="YesNoFormatter"/>.</param>
    /// <param name="assemblies">Assemblies that contain the enums.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaLinkedWithFormatters(this IServiceCollection services, Action<YesNoFormatterOptions> configureYesNo, params Assembly[] assemblies)
    {
        var options = new YesNoFormatterOptions();

        configureYesNo?.Invoke(options);

        services.Replace(ServiceDescriptor.Singleton(options));

        return services.AddMilvaLinkedWithFormatters(assemblies);
    }

    /// <summary>
    /// Registers <see cref="EnumLocalizedValueFetcher"/> and <see cref="BoolLocalizedValueFetcher"/> as keyed scoped services with their fetcher names.
    /// A key that is already registered is not changed.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMilvaOptionsDataFetchers(this IServiceCollection services)
    {
        services.TryAddKeyedScoped<IOptionsDataFetcher, EnumLocalizedValueFetcher>(EnumLocalizedValueFetcher.FetcherName);
        services.TryAddKeyedScoped<IOptionsDataFetcher, BoolLocalizedValueFetcher>(BoolLocalizedValueFetcher.FetcherName);

        return services;
    }
}
