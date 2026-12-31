namespace Milvasoft.Components.Rest.LinkedWithFormatters;

/// <summary>
/// Options of <see cref="YesNoFormatter"/>.
/// </summary>
public class YesNoFormatterOptions
{
    /// <summary>
    /// Resource key, or the text itself, for true. Default is "Yes".
    /// </summary>
    public string YesKey { get; set; } = "Yes";

    /// <summary>
    /// Resource key, or the text itself, for false. Default is "No".
    /// </summary>
    public string NoKey { get; set; } = "No";
}
