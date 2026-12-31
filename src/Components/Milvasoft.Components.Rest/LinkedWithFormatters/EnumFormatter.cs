using Milvasoft.Attributes.Annotations;

namespace Milvasoft.Components.Rest.LinkedWithFormatters;

/// <summary>
/// Converts an enum value to its localized display name. The resource key is "{enum type name}.{value name}", for example "OrderStatus.Shipped".
/// </summary>
/// <remarks>
/// It is registered per enum with the service key "Enum.{enum type name}":
/// <code>
/// [LinkedWith&lt;EnumFormatter&lt;OrderStatus&gt;&gt;(nameof(Status), $"{EnumFormatter&lt;OrderStatus&gt;.FormatterName}.{nameof(OrderStatus)}")]
/// public string StatusName { get; set; }
/// </code>
/// </remarks>
/// <typeparam name="TEnum">Type of the enum.</typeparam>
/// <param name="milvaLocalizer">Localizer of the display names. When it is null, the name of the enum value is used.</param>
public class EnumFormatter<TEnum>(IMilvaLocalizer milvaLocalizer = null) : ILinkedWithFormatter where TEnum : Enum
{
    private readonly IMilvaLocalizer _milvaLocalizer = milvaLocalizer;

    /// <summary>
    /// First part of the service key. The full key is "Enum.{enum type name}".
    /// </summary>
    public const string FormatterName = "Enum";

    /// <summary>
    /// Returns the display name of the enum value.
    /// </summary>
    /// <param name="value">Value to format.</param>
    /// <returns>
    /// Localized name, or the name of the value when there is no resource for it. Null for null.
    /// The string representation when <paramref name="value"/> is not a <typeparamref name="TEnum"/>.
    /// </returns>
    public object Format(object value)
    {
        if (value is not TEnum)
            return value?.ToString();

        var localizedValue = _milvaLocalizer?[$"{typeof(TEnum).Name}.{value}"];

        return localizedValue?.ResourceFound == true ? localizedValue.Value : value.ToString();
    }
}
