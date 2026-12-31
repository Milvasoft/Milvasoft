using Milvasoft.Core.Utils.Constants;
using System.Reflection;

namespace Milvasoft.Localization.Resx.MissingKeys;

/// <summary>
/// Options of <see cref="MissingResxKeyFinder"/>. Only <see cref="ResourcesFolderPath"/> is required, every other property adds a source of required keys.
/// </summary>
public class MissingResxKeyOptions
{
    /// <summary>
    /// Folder that contains the .resx files. Sub folders are included.
    /// </summary>
    public string ResourcesFolderPath { get; set; }

    /// <summary>
    /// Folder whose .cs files are scanned for keys: <c>localizer["Key"]</c>, <c>localizer[nameof(Type.Member)]</c> and <c>LocalizerKeys.Name</c>.
    /// Any variable whose name ends with "localizer" counts. Keys built at run time cannot be found, add them to <see cref="AdditionalKeys"/>.
    /// Null skips the scan.
    /// </summary>
    public string SourceFolderPath { get; set; }

    /// <summary>
    /// Names of the folders skipped in <see cref="SourceFolderPath"/>. Default is <c>bin</c> and <c>obj</c>.
    /// </summary>
    public List<string> ExcludedSourceFolderNames { get; set; } = ["bin", "obj"];

    /// <summary>
    /// Types whose public string constants are keys, for example the message key class of the application.
    /// </summary>
    public List<Type> KeyConstantTypes { get; set; } = [];

    /// <summary>
    /// Assemblies whose public enums are localized with <c>{EnumName}.{Value}</c> keys.
    /// </summary>
    public List<Assembly> EnumAssemblies { get; set; } = [];

    /// <summary>
    /// Selects the enums of <see cref="EnumAssemblies"/> that are localized. Null selects all.
    /// </summary>
    public Func<Type, bool> EnumFilter { get; set; }

    /// <summary>
    /// Whether <c>{EnumName}</c> is required in addition to <c>{EnumName}.{Value}</c>. Default is true.
    /// </summary>
    public bool RequireEnumNames { get; set; } = true;

    /// <summary>
    /// Assemblies of the application. The <see cref="LocalizerKeys"/> used by the Milvasoft assemblies they reference, directly or indirectly, are required.
    /// </summary>
    public List<Assembly> ApplicationAssemblies { get; set; } = [];

    /// <summary>
    /// Keys that no other option finds, for example keys built at run time or from data.
    /// </summary>
    public List<string> AdditionalKeys { get; set; } = [];

    /// <summary>
    /// Keys that are never reported.
    /// </summary>
    public List<string> IgnoredKeys { get; set; } = [];

    /// <summary>
    /// Whether a key found in the resource of a parent culture (<c>tr</c> for <c>tr-TR</c>, then the neutral resource) counts as found.
    /// Default is false: every culture must have its own text.
    /// </summary>
    public bool IncludeParentCultures { get; set; }
}
