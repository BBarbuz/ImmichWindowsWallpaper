using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>Wynik sprawdzenia połączenia (CON-4).</summary>
public sealed record ImmichConnection(ImmichServerVersion Version, IReadOnlyList<string> Permissions);

/// <summary>Logowanie, tworzenie klucza API i walidacja połączenia (CON-1–CON-5).</summary>
public static class ImmichConnector
{
    /// <summary>CON-3: minimalne uprawnienia klucza. Zmiana wymaga zgody (CLAUDE.md).</summary>
    public static IReadOnlyList<string> RequiredPermissions { get; } = ["album.read", "asset.read", "asset.view"];

    /// <summary>Uprawnienie „wszystko” w Immich.</summary>
    public const string AllPermissions = "all";

    /// <summary>CON-2: strona kluczy API w interfejsie WWW Immich (sprawdzone na v2.4.1 i v3.4.2).</summary>
    public static Uri GetApiKeysPage(Uri serverUrl)
    {
        ArgumentNullException.ThrowIfNull(serverUrl);
        return new Uri(serverUrl, "user-settings?isOpen=api-keys");
    }

    /// <summary>
    /// WP-11: strona zdjęcia w interfejsie WWW Immich (<c>/photos/{id}</c>, sprawdzone na v2.4.1 i v3.4.2).
    /// Przeglądarka użytkownika ma własne logowanie; klucz API nie trafia do adresu.
    /// </summary>
    public static Uri GetPhotoPage(Uri serverUrl, string assetId)
    {
        ArgumentNullException.ThrowIfNull(serverUrl);
        if (!ImmichClient.IsValidId(assetId))
        {
            throw new ArgumentException("Invalid asset id.", nameof(assetId));
        }

        var root = serverUrl.AbsoluteUri.EndsWith('/') ? serverUrl : new Uri(serverUrl.AbsoluteUri + "/");
        return new Uri(root, "photos/" + assetId);
    }

    /// <summary>CON-1: nazwa klucza widoczna w Immich, np. „ImmichWindowsWallpaper – DOM-PC”.</summary>
    public static string GetApiKeyName(string machineName) =>
        $"{AppInfo.ProductName} – {(string.IsNullOrWhiteSpace(machineName) ? "Windows" : machineName.Trim())}";

    /// <summary>CON-4, CON-5: czy serwer odpowiada jak Immich i ma wspieraną wersję.</summary>
    public static async Task<ImmichServerVersion> CheckServerAsync(ImmichClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        await client.PingAsync(cancellationToken).ConfigureAwait(false);
        var version = await client.GetVersionAsync(cancellationToken).ConfigureAwait(false);
        return version.IsSupported
            ? version
            : throw new ImmichException(
                ImmichErrorKind.UnsupportedVersion,
                $"Immich {version} is older than the supported {ImmichServerVersion.MinimumSupported}.")
            {
                ServerVersion = version,
            };
    }

    /// <summary>
    /// CON-1: loguje się e-mailem i hasłem, tworzy klucz z minimalnymi uprawnieniami i wylogowuje sesję
    /// (także po błędzie). Hasło i token sesji są tylko w pamięci i są maskowane w logach.
    /// </summary>
    public static async Task<string> CreateApiKeyAsync(
        ImmichClient client,
        string email,
        string password,
        string machineName,
        SecretMasker? masker,
        IAppLog log,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(log);
        masker?.Register(password);

        await CheckServerAsync(client, cancellationToken).ConfigureAwait(false);
        var token = await client.LoginAsync(email, password, cancellationToken).ConfigureAwait(false);
        masker?.Register(token);
        try
        {
            var secret = await client.CreateApiKeyAsync(token, GetApiKeyName(machineName), RequiredPermissions, cancellationToken)
                .ConfigureAwait(false);
            masker?.Register(secret);
            log.Info("API key created on the Immich server.");
            return secret;
        }
        finally
        {
            try
            {
                await client.LogoutAsync(token, CancellationToken.None).ConfigureAwait(false);
            }
            catch (ImmichException ex)
            {
                log.Warn($"Logging out of the temporary session failed: {ex.Message}");
            }
        }
    }

    /// <summary>CON-4: sprawdza serwer, wersję i uprawnienia klucza. Brak uprawnienia: <see cref="ImmichErrorKind.MissingPermission"/>.</summary>
    public static async Task<ImmichConnection> ValidateAsync(ImmichClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!client.HasApiKey)
        {
            throw new InvalidOperationException("The client has no API key.");
        }

        var version = await CheckServerAsync(client, cancellationToken).ConfigureAwait(false);
        var permissions = await client.GetApiKeyPermissionsAsync(cancellationToken).ConfigureAwait(false);
        if (permissions is null)
        {
            // Serwer bez /api/api-keys/me: brakujące uprawnienie wyjdzie przy pierwszym zapytaniu (403).
            await client.GetAlbumsAsync(cancellationToken).ConfigureAwait(false);
            return new ImmichConnection(version, []);
        }

        var missing = GetMissingPermissions(permissions);
        return missing.Count == 0
            ? new ImmichConnection(version, permissions)
            : throw new ImmichException(ImmichErrorKind.MissingPermission, "The API key lacks: " + string.Join(", ", missing))
            {
                MissingPermissions = missing,
            };
    }

    public static IReadOnlyList<string> GetMissingPermissions(IReadOnlyCollection<string> granted)
    {
        ArgumentNullException.ThrowIfNull(granted);
        return granted.Contains(AllPermissions, StringComparer.Ordinal)
            ? []
            : [.. RequiredPermissions.Where(p => !granted.Contains(p, StringComparer.Ordinal))];
    }
}
