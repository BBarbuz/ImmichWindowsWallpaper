using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ImmichWindowsWallpaper.Core.Logging;

/// <summary>
/// Maskuje sekrety w tekstach logów i diagnostyki (NFR „Sekrety”): znane wartości (np. bieżący klucz API)
/// oraz wszystko, co wygląda jak para „nazwa sekretu = wartość”.
/// </summary>
public sealed partial class SecretMasker
{
    public const string Mask = "***";

    /// <summary>Krótsze wartości nie są rejestrowane, żeby nie maskować przypadkowych fragmentów tekstu.</summary>
    private const int MinimumSecretLength = 6;

    private readonly ConcurrentDictionary<string, byte> _secrets = new(StringComparer.Ordinal);

    /// <summary>Rejestruje konkretną wartość, która nigdy nie może trafić do logu.</summary>
    public void Register(string? secret)
    {
        if (!string.IsNullOrEmpty(secret) && secret.Length >= MinimumSecretLength)
        {
            _secrets.TryAdd(secret, 0);
        }
    }

    public string Apply(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        foreach (var secret in _secrets.Keys)
        {
            text = text.Replace(secret, Mask, StringComparison.Ordinal);
        }

        text = BearerPattern().Replace(text, "${prefix}" + Mask);
        return NamedSecretPattern().Replace(text, "${name}${separator}" + Mask);
    }

    [GeneratedRegex(@"(?<prefix>\b(?:Bearer|Basic)\s+)(?!\*\*\*)[^\s""',;]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(
        @"(?<name>\b(?:x-api-key|api[_-]?key|access[_-]?token|refresh[_-]?token|token|password|passwd|secret|authorization|cookie)\b)(?<separator>[""']?\s*[:=]\s*[""']?)(?!\*\*\*|(?:Bearer|Basic)\s)[^\s""',;&}]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedSecretPattern();
}
