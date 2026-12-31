using Microsoft.AspNetCore.Http;

namespace Milvasoft.Middlewares.ExceptionHandling;

/// <summary>
/// Masks the parts of a request that can carry credentials before they are logged.
/// </summary>
internal static class RequestLogMasker
{
    internal const string Mask = "***";

    /// <summary>
    /// Headers of the request. Only the values of <see cref="ExceptionHandlingOptions.LoggedHeaders"/> are kept, unless
    /// <see cref="ExceptionHandlingOptions.LogUnlistedHeaders"/> is enabled. Sensitive names are masked in both cases.
    /// </summary>
    internal static Dictionary<string, string> Headers(HttpRequest request, ExceptionHandlingOptions options)
        => request.Headers.ToDictionary(header => header.Key,
                                        header => (options.LogUnlistedHeaders || options.LoggedHeaders.Contains(header.Key)) && !IsSensitive(header.Key, options)
                                                      ? header.Value.ToString()
                                                      : Mask,
                                        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Path of the request. Segments that are the value of a sensitive route parameter are masked.
    /// </summary>
    internal static string Path(HttpRequest request, ExceptionHandlingOptions options)
    {
        var segments = $"{request.PathBase.Value}{request.Path.Value}".Split('/');

        foreach (var routeValue in request.RouteValues)
        {
            var value = routeValue.Value?.ToString();

            if (string.IsNullOrEmpty(value) || !IsSensitive(routeValue.Key, options))
                continue;

            // A catch-all parameter has a value with more than one segment.
            if (value.Contains('/'))
                return Mask;

            for (var i = 0; i < segments.Length; i++)
                if (string.Equals(segments[i], value, StringComparison.OrdinalIgnoreCase))
                    segments[i] = Mask;
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// Query string of the request with the values of sensitive parameters masked.
    /// </summary>
    internal static string QueryString(HttpRequest request, ExceptionHandlingOptions options)
    {
        var query = request.QueryString.Value;

        if (string.IsNullOrEmpty(query))
            return string.Empty;

        var parts = query.TrimStart('?').Split('&');

        for (var i = 0; i < parts.Length; i++)
        {
            var separator = parts[i].IndexOf('=');

            if (separator < 0)
                continue;

            var name = Decode(parts[i][..separator]);
            var value = Decode(parts[i][(separator + 1)..]);

            // A value can be another address with its own query string, such as a return url that carries a token.
            if (IsSensitive(name, options) || (value.Contains('=') && ContainsSensitiveFragment(Normalize(value), options)))
                parts[i] = $"{parts[i][..separator]}={Mask}";
        }

        return $"?{string.Join('&', parts)}";
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

    private static bool IsSensitive(string name, ExceptionHandlingOptions options)
    {
        var normalized = Normalize(name);

        return ContainsSensitiveFragment(normalized, options) || options.SensitiveNames.Any(n => Normalize(n) == normalized);
    }

    private static bool ContainsSensitiveFragment(string normalized, ExceptionHandlingOptions options)
        => options.SensitiveNameFragments.Select(Normalize).Any(fragment => fragment.Length > 0 && normalized.Contains(fragment, StringComparison.Ordinal));

    private static string Normalize(string name) => string.Concat((name ?? string.Empty).Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
