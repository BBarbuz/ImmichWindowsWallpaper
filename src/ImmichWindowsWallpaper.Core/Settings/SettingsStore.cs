using System.Text.Json.Nodes;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>Plik <c>settings.json</c>: odczyt z migracjami (UPD-3), odzyskiwanie po uszkodzeniu, zapis atomowy.</summary>
public sealed class SettingsStore
{
    /// <summary>Migracje formatu: klucz = wersja źródłowa.</summary>
    private static readonly Dictionary<int, Action<JsonObject>> Migrations = new()
    {
        [1] = MigrateFrom1,
    };

    private readonly JsonFileStore<AppSettings> _store;
    private bool _readOnly;

    public SettingsStore(string path, IAppLog log)
    {
        _store = new JsonFileStore<AppSettings>(
            path,
            CoreJsonContext.Default.AppSettings,
            static () => new AppSettings(),
            AppSettings.CurrentSchemaVersion,
            log,
            Migrations);
    }

    public JsonLoadResult<AppSettings> Load()
    {
        var result = _store.Load();
        _readOnly = result.Status == JsonLoadStatus.FromNewerVersion;
        var normalized = result.Value.Normalize();

        if (result.Status == JsonLoadStatus.Missing)
        {
            // Plik z wartościami domyślnymi ułatwia ręczną konfigurację przed kreatorem (M4).
            _store.Save(normalized);
        }

        return result with { Value = normalized };
    }

    /// <summary>
    /// 1 → 2 (M3, NET-1): jedno pole <c>serverUrl</c> staje się pierwszym adresem na liście <c>serverAddresses</c>,
    /// bez warunku sieci. Nazwa jest uzupełniana z adresu przy normalizacji.
    /// </summary>
    private static void MigrateFrom1(JsonObject settings)
    {
        var url = settings["serverUrl"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        settings.Remove("serverUrl");
        if (!string.IsNullOrWhiteSpace(url) && settings["serverAddresses"] is null)
        {
            settings["serverAddresses"] = new JsonArray(new JsonObject { ["name"] = string.Empty, ["url"] = url.Trim() });
        }
    }

    /// <summary>Zapisuje ustawienia. Nie nadpisuje pliku z nowszej wersji aplikacji (np. po powrocie do starszej wersji).</summary>
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_readOnly)
        {
            return false;
        }

        _store.Save(settings.Normalize());
        return true;
    }
}
