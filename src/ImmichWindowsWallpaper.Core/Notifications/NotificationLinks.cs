using System.Security.Cryptography;

namespace ImmichWindowsWallpaper.Core.Notifications;

/// <summary>Przyciski powiadomień i kliknięcie samego powiadomienia.</summary>
public enum NotificationAction
{
    /// <summary>OFF-3: kliknięcie powiadomienia otwiera diagnostykę.</summary>
    Diagnostics,

    /// <summary>„Sprawdź ustawienia”.</summary>
    Settings,

    /// <summary>„Nie przypominaj”.</summary>
    Dismiss,

    /// <summary>„Zaloguj ponownie”.</summary>
    SignIn,

    /// <summary>Wybór innego albumu.</summary>
    Albums,

    /// <summary>WP-9: „Wróć do zdjęć z Immich”.</summary>
    Resume,

    /// <summary>UPD-1: „Zainstaluj”.</summary>
    Install,

    /// <summary>UPD-1, wersja przenośna: strona wydania.</summary>
    ReleasePage,
}

/// <summary>
/// OFF-4: przyciski natywnych powiadomień uruchamiają adres <c>immich-wallpaper:akcja?key=…&amp;t=…</c>, który trafia do
/// działającej aplikacji. Losowy token zapisany lokalnie sprawia, że strona internetowa nie wywoła akcji
/// (np. „Zainstaluj”) linkiem; adres bez ważnego tokenu otwiera najwyżej okno diagnostyki.
/// </summary>
public static class NotificationLinks
{
    public const string Scheme = "immich-wallpaper";

    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public static string Build(NotificationAction action, string? alertKey, string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        var query = "t=" + Uri.EscapeDataString(token);
        if (!string.IsNullOrEmpty(alertKey))
        {
            query += "&key=" + Uri.EscapeDataString(alertKey);
        }

        return $"{Scheme}:{action.ToString().ToLowerInvariant()}?{query}";
    }

    /// <summary>Rozpoznaje adres z powiadomienia. Bez ważnego tokenu: tylko <see cref="NotificationAction.Diagnostics"/>.</summary>
    public static bool TryParse(string? link, string expectedToken, out NotificationAction action, out string? alertKey)
    {
        action = NotificationAction.Diagnostics;
        alertKey = null;
        if (string.IsNullOrEmpty(link) || !link.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase) || link.Length > 2048)
        {
            return false;
        }

        var rest = link[(Scheme.Length + 1)..];
        var question = rest.IndexOf('?', StringComparison.Ordinal);
        var name = question >= 0 ? rest[..question] : rest;
        string? token = null;
        if (question >= 0)
        {
            foreach (var pair in rest[(question + 1)..].Split('&'))
            {
                var eq = pair.IndexOf('=', StringComparison.Ordinal);
                if (eq <= 0)
                {
                    continue;
                }

                var value = Uri.UnescapeDataString(pair[(eq + 1)..]);
                switch (pair[..eq])
                {
                    case "t":
                        token = value;
                        break;
                    case "key":
                        alertKey = value;
                        break;
                }
            }
        }

        var trusted = token is not null && !string.IsNullOrEmpty(expectedToken)
            && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(token), System.Text.Encoding.UTF8.GetBytes(expectedToken));
        if (!trusted || !Enum.TryParse(name, ignoreCase: true, out action) || !Enum.IsDefined(action))
        {
            action = NotificationAction.Diagnostics;
            alertKey = null;
        }

        return true;
    }
}
