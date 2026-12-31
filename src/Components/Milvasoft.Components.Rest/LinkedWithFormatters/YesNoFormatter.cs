using Milvasoft.Attributes.Annotations;

namespace Milvasoft.Components.Rest.LinkedWithFormatters;

/// <summary>
/// Converts a boolean value to a localized "yes" or "no" text. The texts are set with <see cref="YesNoFormatterOptions"/>.
/// </summary>
/// <remarks>
/// <code>
/// [LinkedWith&lt;YesNoFormatter&gt;(nameof(IsActive), YesNoFormatter.FormatterName)]
/// public string IsActiveText { get; set; }
/// </code>
/// </remarks>
/// <param name="milvaLocalizer">Localizer of the texts. When it is null, the texts in the options are used as they are.</param>
/// <param name="options">Resource keys or texts. When it is null, the default options are used.</param>
public class YesNoFormatter(IMilvaLocalizer milvaLocalizer = null, YesNoFormatterOptions options = null) : ILinkedWithFormatter
{
    private readonly IMilvaLocalizer _milvaLocalizer = milvaLocalizer;
    private readonly YesNoFormatterOptions _options = options ?? new YesNoFormatterOptions();

    /// <summary>
    /// Service key of the formatter.
    /// </summary>
    public const string FormatterName = "YesNo";

    /// <summary>
    /// Returns the text of the boolean value.
    /// </summary>
    /// <param name="value">Value to format.</param>
    /// <returns>
    /// Localized text, or the configured key when there is no resource for it. Null for null.
    /// The string representation when <paramref name="value"/> is not a boolean.
    /// </returns>
    public object Format(object value)
    {
        if (value is not bool boolValue)
            return value?.ToString();

        var key = boolValue ? _options.YesKey : _options.NoKey;

        var localizedValue = _milvaLocalizer?[key];

        return localizedValue?.ResourceFound == true ? localizedValue.Value : key;
    }
}
