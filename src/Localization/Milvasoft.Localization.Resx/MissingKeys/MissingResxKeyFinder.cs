using Milvasoft.Core.Exceptions;
using Milvasoft.Core.Utils.Constants;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Milvasoft.Localization.Resx.MissingKeys;

/// <summary>
/// Finds localization keys that the application uses but are missing from the .resx files. Intended for a unit test or a development time check,
/// because it reads the source tree.
/// </summary>
public static partial class MissingResxKeyFinder
{
    private const string _libraryAssemblyPrefix = "Milvasoft";
    private const string _resxExtension = ".resx";

    /// <summary>
    /// Finds the missing keys.
    /// </summary>
    /// <remarks>
    /// Resources may be split into several files (<c>SharedResource.en-US.resx</c>, <c>Modules/Orders.en-US.resx</c>). Two rules apply:
    /// a required key must exist in at least one file of every culture, and a resource must have the same keys in every culture.
    /// A resource that has only a neutral file is valid for every culture.
    /// </remarks>
    /// <param name="options">What to check.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Missing keys ordered by culture, file and key. Empty when nothing is missing.</returns>
    /// <exception cref="MilvaDeveloperException"><see cref="MissingResxKeyOptions.ResourcesFolderPath"/> is not set.</exception>
    /// <exception cref="DirectoryNotFoundException">A configured folder does not exist.</exception>
    /// <exception cref="FileNotFoundException">The resources folder has no .resx file.</exception>
    public static async Task<IReadOnlyList<MissingResxKey>> FindAsync(MissingResxKeyOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.ResourcesFolderPath))
            throw new MilvaDeveloperException($"Please provide {nameof(MissingResxKeyOptions.ResourcesFolderPath)}.");

        var files = await ReadResxFilesAsync(options.ResourcesFolderPath, ct);

        var requiredKeys = await GetRequiredKeysAsync(options, ct);

        var ignoredKeys = (options.IgnoredKeys ?? []).ToHashSet(StringComparer.Ordinal);

        var missingKeys = Compare(files, requiredKeys, options.IncludeParentCultures);

        return [.. missingKeys.Where(m => !ignoredKeys.Contains(m.Key))
                              .OrderBy(m => m.Culture, StringComparer.Ordinal)
                              .ThenBy(m => m.ResourceFile, StringComparer.Ordinal)
                              .ThenBy(m => m.Key, StringComparer.Ordinal)];
    }

    #region Comparison

    private static List<MissingResxKey> Compare(List<ResxFile> files, HashSet<string> requiredKeys, bool includeParentCultures)
    {
        var missingKeys = new List<MissingResxKey>();

        var cultures = files.Select(f => f.Culture).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var resources = files.GroupBy(f => f.ResourceName, StringComparer.OrdinalIgnoreCase).ToList();

        // Resources without any culture specific file are language independent.
        var sharedKeys = resources.Where(r => r.All(f => f.Culture.Length == 0)).SelectMany(r => r).SelectMany(f => f.Keys).ToHashSet(StringComparer.Ordinal);

        foreach (var resource in resources.Where(r => r.Any(f => f.Culture.Length > 0)))
        {
            var resourceKeys = resource.SelectMany(f => f.Keys).ToHashSet(StringComparer.Ordinal);

            var expectedCultures = resource.Any(f => f.Culture.Length == 0) ? cultures.Append(string.Empty) : cultures;

            foreach (var culture in expectedCultures)
            {
                var resourceFile = culture.Length == 0 ? $"{resource.Key}{_resxExtension}" : $"{resource.Key}.{culture}{_resxExtension}";

                missingKeys.AddRange(resourceKeys.Except(GetKeys(resource, culture, includeParentCultures)).Select(key => new MissingResxKey(key, culture, resourceFile)));
            }
        }

        var reported = missingKeys.Select(m => (m.Key, m.Culture)).ToHashSet();

        foreach (var culture in cultures.Count > 0 ? cultures : [string.Empty])
            missingKeys.AddRange(requiredKeys.Except(GetKeys(files, culture, includeParentCultures))
                                             .Except(sharedKeys)
                                             .Where(key => !reported.Contains((key, culture)))
                                             .Select(key => new MissingResxKey(key, culture, null)));

        return missingKeys;
    }

    private static HashSet<string> GetKeys(IEnumerable<ResxFile> files, string culture, bool includeParentCultures)
    {
        List<string> acceptedCultures = [culture];

        // Parents are taken from the name (zh-Hant-TW, zh-Hant, zh, neutral), so it works for cultures the machine does not know.
        while (includeParentCultures && acceptedCultures[^1].Length > 0)
        {
            var current = acceptedCultures[^1];

            acceptedCultures.Add(current[..Math.Max(current.LastIndexOf('-'), 0)]);
        }

        return files.Where(f => acceptedCultures.Contains(f.Culture, StringComparer.OrdinalIgnoreCase)).SelectMany(f => f.Keys).ToHashSet(StringComparer.Ordinal);
    }

    #endregion

    #region Resx files

    private sealed record ResxFile(string ResourceName, string Culture, HashSet<string> Keys);

    private static async Task<List<ResxFile>> ReadResxFilesAsync(string folderPath, CancellationToken ct)
    {
        ThrowIfFolderNotFound(folderPath);

        var files = new List<ResxFile>();

        var languages = CultureInfo.GetCultures(CultureTypes.NeutralCultures).Select(c => c.TwoLetterISOLanguageName).Where(l => l != CultureInfo.InvariantCulture.TwoLetterISOLanguageName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var filePath in Directory.EnumerateFiles(folderPath, $"*{_resxExtension}", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            await using var stream = File.OpenRead(filePath);

            var document = await XDocument.LoadAsync(stream, LoadOptions.None, ct);

            var keys = document.Descendants("data")
                               .Where(e => e.Attribute("name") != null && e.Element("value") != null)
                               .Select(e => e.Attribute("name").Value)
                               .ToHashSet(StringComparer.Ordinal);

            var relativePath = Path.GetRelativePath(folderPath, filePath).Replace('\\', '/');

            var (resourceName, culture) = SplitCulture(relativePath[..^_resxExtension.Length], languages);

            files.Add(new ResxFile(resourceName, culture, keys));
        }

        if (files.Count == 0)
            throw new FileNotFoundException($"No resx file found in '{folderPath}'.");

        return files;
    }

    /// <summary>
    /// Splits <c>Modules/Orders.en-US</c> into <c>Modules/Orders</c> and <c>en-US</c>. The culture is empty for a neutral resource, also when its name has dots.
    /// </summary>
    private static (string ResourceName, string Culture) SplitCulture(string path, HashSet<string> languages)
    {
        var separatorIndex = path.LastIndexOf('.');

        if (separatorIndex <= path.LastIndexOf('/'))
            return (path, string.Empty);

        var suffix = path[(separatorIndex + 1)..];

        // No language is known in globalization invariant mode, the shape of the name decides then.
        var isCulture = CultureNameRegex().IsMatch(suffix) && (languages.Count == 0 || languages.Contains(suffix.Split('-')[0]));

        return isCulture ? (path[..separatorIndex], suffix) : (path, string.Empty);
    }

    #endregion

    #region Required keys

    private static async Task<HashSet<string>> GetRequiredKeysAsync(MissingResxKeyOptions options, CancellationToken ct)
    {
        var requiredKeys = new HashSet<string>(options.AdditionalKeys ?? [], StringComparer.Ordinal);

        foreach (var type in options.KeyConstantTypes ?? [])
            requiredKeys.UnionWith(GetStringConstants(type).Values);

        foreach (var enumType in (options.EnumAssemblies ?? []).SelectMany(a => a.GetExportedTypes()).Where(t => t.IsEnum && options.EnumFilter?.Invoke(t) != false))
        {
            if (options.RequireEnumNames)
                requiredKeys.Add(enumType.Name);

            requiredKeys.UnionWith(Enum.GetNames(enumType).Select(name => $"{enumType.Name}.{name}"));
        }

        if (!string.IsNullOrWhiteSpace(options.SourceFolderPath))
            await AddKeysFromSourceCodeAsync(requiredKeys, options, ct);

        AddLibraryKeys(requiredKeys, options.ApplicationAssemblies ?? [], ct);

        return requiredKeys;
    }

    private static async Task AddKeysFromSourceCodeAsync(HashSet<string> keys, MissingResxKeyOptions options, CancellationToken ct)
    {
        ThrowIfFolderNotFound(options.SourceFolderPath);

        var excludedFolderNames = options.ExcludedSourceFolderNames ?? [];

        var localizerKeys = GetStringConstants(typeof(LocalizerKeys));

        var sourceFiles = Directory.EnumerateFiles(options.SourceFolderPath, "*.cs", SearchOption.AllDirectories)
                                   .Where(file => !Path.GetRelativePath(options.SourceFolderPath, file)
                                                       .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                                       .SkipLast(1)
                                                       .Any(folder => excludedFolderNames.Contains(folder, StringComparer.OrdinalIgnoreCase)));

        foreach (var sourceFile in sourceFiles)
        {
            // Lines that contain only a comment, XML docs included, are removed so that examples in comments are not reported.
            var content = CommentLineRegex().Replace(await File.ReadAllTextAsync(sourceFile, ct), string.Empty);

            keys.UnionWith(LiteralKeyRegex().Matches(content).Select(m => m.Groups["key"].Value));

            keys.UnionWith(NameofKeyRegex().Matches(content).Select(m => m.Groups["expression"].Value.Split('.')[^1]));

            foreach (var name in LocalizerKeysReferenceRegex().Matches(content).Select(m => m.Groups["name"].Value))
                if (localizerKeys.TryGetValue(name, out var key))
                    keys.Add(key);
        }
    }

    /// <summary>
    /// Adds the <see cref="LocalizerKeys"/> values that are string literals in the Milvasoft assemblies referenced by <paramref name="applicationAssemblies"/>.
    /// Values with whitespace are fallback sentences, not resource keys.
    /// </summary>
    private static void AddLibraryKeys(HashSet<string> keys, List<Assembly> applicationAssemblies, CancellationToken ct)
    {
        var localizerKeys = GetStringConstants(typeof(LocalizerKeys)).Values.Where(value => !value.Any(char.IsWhiteSpace)).ToHashSet(StringComparer.Ordinal);

        foreach (var assemblyPath in GetReferencedLibraryPaths(applicationAssemblies))
        {
            ct.ThrowIfCancellationRequested();

            using var stream = File.OpenRead(assemblyPath);
            using var peReader = new PEReader(stream);

            if (!peReader.HasMetadata)
                continue;

            var metadataReader = peReader.GetMetadataReader();

            if (metadataReader.GetHeapSize(HeapIndex.UserString) <= 1)
                continue;

            for (var handle = MetadataTokens.UserStringHandle(1); !handle.IsNil; handle = metadataReader.GetNextHandle(handle))
            {
                var literal = metadataReader.GetUserString(handle);

                if (localizerKeys.Contains(literal))
                    keys.Add(literal);
            }
        }
    }

    private static HashSet<string> GetReferencedLibraryPaths(List<Assembly> applicationAssemblies)
    {
        var assemblyPaths = new HashSet<string>();
        var visitedAssemblyNames = new HashSet<string>();
        var assemblies = new Queue<Assembly>(applicationAssemblies);

        while (assemblies.Count > 0)
        {
            foreach (var reference in assemblies.Dequeue().GetReferencedAssemblies())
            {
                if (!reference.Name.StartsWith(_libraryAssemblyPrefix, StringComparison.Ordinal) || !visitedAssemblyNames.Add(reference.Name))
                    continue;

                Assembly referencedAssembly;

                try
                {
                    referencedAssembly = Assembly.Load(reference);
                }
                catch (FileNotFoundException)
                {
                    continue;
                }

                assemblies.Enqueue(referencedAssembly);

                // Empty in single file applications.
                if (!string.IsNullOrWhiteSpace(referencedAssembly.Location))
                    assemblyPaths.Add(referencedAssembly.Location);
            }
        }

        return assemblyPaths;
    }

    private static Dictionary<string, string> GetStringConstants(Type type)
        => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
               .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.GetRawConstantValue() != null)
               .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue());

    #endregion

    private static void ThrowIfFolderNotFound(string folderPath)
    {
        if (!Directory.Exists(folderPath))
            throw new DirectoryNotFoundException($"Folder '{folderPath}' not found.");
    }

    [GeneratedRegex(@"[Ll]ocalizer\??\[\s*""(?<key>[^""]+)""")]
    private static partial Regex LiteralKeyRegex();

    [GeneratedRegex(@"[Ll]ocalizer\??\[\s*nameof\((?<expression>[\w\.]+)\)")]
    private static partial Regex NameofKeyRegex();

    [GeneratedRegex(@"\bLocalizerKeys\.(?<name>\w+)")]
    private static partial Regex LocalizerKeysReferenceRegex();

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex CommentLineRegex();

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{1,8})*$")]
    private static partial Regex CultureNameRegex();
}
