namespace Milvasoft.Localization.Resx.MissingKeys;

/// <summary>
/// A localization key that is missing from the .resx files of one culture.
/// </summary>
/// <param name="Key">The missing key.</param>
/// <param name="Culture">Culture name, for example <c>en-US</c>. Empty for the neutral resource (<c>SharedResource.resx</c>).</param>
/// <param name="ResourceFile">
/// Path of the file the key is missing from, relative to <see cref="MissingResxKeyOptions.ResourcesFolderPath"/>, when the same resource
/// has the key in another culture. The file may not exist at all. Null when the key is required but no resource has it in <paramref name="Culture"/>.
/// </param>
public sealed record MissingResxKey(string Key, string Culture, string ResourceFile);
