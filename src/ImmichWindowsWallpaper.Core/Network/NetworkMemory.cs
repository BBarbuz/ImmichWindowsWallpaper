using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Network;

/// <summary>Zawartość <c>network.json</c>: ostatnio wybrany adres dla każdej sieci (NET-4).</summary>
public sealed class NetworkMemoryFile
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

#pragma warning disable CA2227 // Kolekcja jest serializowana do JSON.
    public List<RememberedAddress> Networks { get; set; } = [];
#pragma warning restore CA2227
}

public sealed record RememberedAddress(string NetworkKey, string Url, DateTimeOffset UsedUtc);

/// <summary>
/// NET-4: wynik wyboru adresu zapamiętany dla sieci, żeby kolejny start od razu pokazywał ostatni adres.
/// To dane pomocnicze, odtwarzalne pingiem, dlatego są w osobnym pliku stanu, a nie w ustawieniach.
/// </summary>
public sealed class NetworkMemory
{
    /// <summary>Starsze wpisy (np. hotele z podróży) są zapominane.</summary>
    public const int MaxNetworks = 32;

    private readonly JsonFileStore<NetworkMemoryFile>? _store;
    private readonly Lock _gate = new();
    private readonly NetworkMemoryFile _file;

    /// <param name="path">null: tylko w pamięci (testy, okno połączenia).</param>
    public NetworkMemory(string? path, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (path is null)
        {
            _file = new NetworkMemoryFile();
            return;
        }

        _store = new JsonFileStore<NetworkMemoryFile>(
            path,
            CoreJsonContext.Default.NetworkMemoryFile,
            static () => new NetworkMemoryFile(),
            NetworkMemoryFile.CurrentSchemaVersion,
            log);
        _file = _store.Load().Value;
        _file.Networks ??= [];
        _file.Networks.RemoveAll(n => n is null || string.IsNullOrEmpty(n.NetworkKey) || string.IsNullOrEmpty(n.Url));
    }

    public string? Get(string networkKey)
    {
        lock (_gate)
        {
            return _file.Networks.Find(n => n.NetworkKey == networkKey)?.Url;
        }
    }

    public void Remember(string networkKey, string url, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            var existing = _file.Networks.Find(n => n.NetworkKey == networkKey);
            if (existing is not null && existing.Url == url && nowUtc - existing.UsedUtc < TimeSpan.FromDays(1))
            {
                return;
            }

            _file.Networks.RemoveAll(n => n.NetworkKey == networkKey);
            _file.Networks.Insert(0, new RememberedAddress(networkKey, url, nowUtc));
            if (_file.Networks.Count > MaxNetworks)
            {
                _file.Networks.RemoveRange(MaxNetworks, _file.Networks.Count - MaxNetworks);
            }

            try
            {
                _store?.Save(_file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Tylko podpowiedź na kolejny start; brak zapisu niczego nie psuje.
            }
        }
    }
}
