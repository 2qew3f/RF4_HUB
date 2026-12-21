namespace Rf4Hub;

internal static class GameRegions
{
    internal const string Default = "CN";

    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        "GL", "RU", "DE", "EN", "CN", "FR", "PL", "US", "JP", "KR", "ES", "IT", "ID"
    };

    internal static string Normalize(string? region)
    {
        var value = (region ?? "").Trim().ToUpperInvariant();
        return Known.Contains(value) ? value : "";
    }

    internal static bool IsSupported(string? region) => Normalize(region).Length > 0;

    internal static string ForLanguage(string? language) => (language ?? "").Trim().ToLowerInvariant() switch
    {
        "zh" or "cn" => "CN",
        "ru" => "RU",
        "fr" => "FR",
        "de" => "DE",
        "pl" => "PL",
        "ko" or "kr" => "KR",
        "es" => "ES",
        "it" => "IT",
        "ja" or "jp" => "JP",
        "id" => "ID",
        // The 4.0.25034 client lists Portuguese in EN but not CN.
        "pt" => "EN",
        "en" => "EN",
        _ => Default
    };
}
