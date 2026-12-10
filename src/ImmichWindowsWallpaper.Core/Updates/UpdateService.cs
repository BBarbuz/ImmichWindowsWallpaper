using System.Globalization;
using System.Security.Cryptography;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Updates;

/// <summary>UPD-1: stan sprawdzania aktualizacji w <c>updates.json</c> (raz na dobę także po restartach).</summary>
public sealed class UpdateState
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Ostatnie udane sprawdzenie.</summary>
    public DateTimeOffset? LastCheckUtc { get; set; }

    /// <summary>Ostatnia próba (także nieudana, np. bez sieci).</summary>
    public DateTimeOffset? LastAttemptUtc { get; set; }

    /// <summary>Najnowsza wersja znaleziona przy ostatnim sprawdzeniu.</summary>
    public string? LatestVersion { get; set; }

    public string? LatestReleasePage { get; set; }
}

/// <summary>UPD-1: weryfikacja podpisu instalatora (Authenticode); od wersji 1.0 wymagana obok sumy SHA256.</summary>
public interface IInstallerSignatureVerifier
{
    /// <summary>null, gdy podpis jest ważny i pochodzi od oczekiwanego wydawcy; w przeciwnym razie powód.</summary>
    string? Verify(string installerPath);
}

/// <summary>
/// UPD-1: raz na dobę sprawdza GitHub Releases (wyłączalne w ustawieniach). „Zainstaluj” pobiera instalator do folderu
/// danych aplikacji (nigdy %TEMP%), sprawdza sumę SHA256 z <c>SHA256SUMS.txt</c> tego wydania, a od wersji 1.0 także podpis.
/// </summary>
public sealed class UpdateService : IDisposable
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    /// <summary>Po nieudanej próbie (np. bez sieci) następna nie wcześniej niż po tym czasie.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromHours(3);

    /// <summary>Instalator Inno Setup w trybie cichym (DIST-3); instalator sam zamyka i uruchamia aplikację ponownie.</summary>
    public const string SilentInstallArguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART";

    /// <summary>Od tej wersji wydania są podpisane (plan podpisu kodu, SignPath).</summary>
    public static readonly AppVersion FirstSignedVersion = new(1, 0, 0, null);

    private const long MaxInstallerBytes = 512L * 1024 * 1024;
    private const long MaxChecksumsBytes = 64 * 1024;

    private readonly GitHubReleases _releases;
    private readonly JsonFileStore<UpdateState> _store;
    private readonly string _downloadDirectory;
    private readonly TimeProvider _time;
    private readonly IAppLog _log;
    private readonly AppVersion _current;
    private readonly string _architecture;
    private readonly IInstallerSignatureVerifier? _signatures;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private UpdateState? _state;
    private UpdateInfo? _available;

    public UpdateService(
        GitHubReleases releases,
        string stateFile,
        string downloadDirectory,
        TimeProvider time,
        IAppLog log,
        string currentVersion,
        string architecture,
        IInstallerSignatureVerifier? signatures = null)
    {
        _releases = releases ?? throw new ArgumentNullException(nameof(releases));
        _downloadDirectory = downloadDirectory;
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _architecture = architecture;
        _signatures = signatures;
        _current = AppVersion.TryParse(currentVersion, out var parsed) ? parsed : new AppVersion(0, 0, 0, null);
        _store = new JsonFileStore<UpdateState>(stateFile, CoreJsonContext.Default.UpdateState, static () => new UpdateState(), UpdateState.CurrentSchemaVersion, log);
    }

    /// <summary>Nowsza wersja znaleziona w tej sesji albo zapamiętana z poprzedniego sprawdzenia.</summary>
    public string? AvailableVersion
    {
        get
        {
            if (_available is { } info)
            {
                return info.Version.ToString();
            }

            var latest = State.LatestVersion;
            return AppVersion.TryParse(latest, out var v) && v > _current ? v.ToString() : null;
        }
    }

    /// <summary>Strona wydania (wersja przenośna: zamiast instalacji).</summary>
    public Uri? AvailableReleasePage =>
        _available?.ReleasePage
        ?? (AvailableVersion is not null && Uri.TryCreate(State.LatestReleasePage, UriKind.Absolute, out var page) ? page : null);

    private UpdateState State => _state ??= _store.Load().Value;

    /// <summary>Sprawdza, jeśli minęła doba od ostatniego udanego sprawdzenia. Zwraca nowszą wersję albo null.</summary>
    public async Task<UpdateInfo?> CheckIfDueAsync(bool enabled, CancellationToken cancellationToken)
    {
        if (!enabled)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _time.GetUtcNow();
            if (!IsDue(State, now))
            {
                return _available;
            }

            try
            {
                return await FetchLockedAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or IOException)
            {
                // Bez sieci albo GitHub nie odpowiada: spróbujemy później, bez żadnego komunikatu.
                _log.Debug($"Update check failed: {ex.Message}");
                return _available;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<UpdateInfo?> FetchLockedAsync(CancellationToken cancellationToken)
    {
        var state = State;
        var now = _time.GetUtcNow();
        state.LastAttemptUtc = now;
        UpdateInfo? latest;
        try
        {
            latest = await _releases.GetLatestAsync(_architecture, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            Save(state);
            throw;
        }

        state.LastCheckUtc = now;
        state.LatestVersion = latest?.Version.ToString();
        state.LatestReleasePage = latest?.ReleasePage.ToString();
        Save(state);

        _available = latest is not null && latest.Version > _current ? latest : null;
        _log.Info(_available is null
            ? $"Update check: {_current} is up to date."
            : $"Update check: version {_available.Version} is available (current {_current}).");
        return _available;
    }

    /// <summary>
    /// Pobiera instalator nowej wersji i sprawdza go. Zwraca ścieżkę gotowego pliku; przy jakimkolwiek niezgodnym
    /// szczególe rzuca <see cref="UpdateException"/> i usuwa pobrany plik.
    /// </summary>
    public async Task<string> DownloadInstallerAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Po restarcie wersja jest znana z updates.json, ale szczegóły wydania (pliki) trzeba pobrać na nowo.
            var info = _available ?? await FetchLockedAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new UpdateException("No newer version is available.");
            if (info.Installer is not { } installer)
            {
                throw new UpdateException($"Release {info.Version} has no installer for {_architecture}.");
            }

            if (info.Checksums is not { } checksums)
            {
                throw new UpdateException($"Release {info.Version} has no {GitHubReleases.ChecksumsFileName}.");
            }

            if (installer.Size <= 0 || installer.Size > MaxInstallerBytes)
            {
                throw new UpdateException($"The installer size ({installer.Size} bytes) is not plausible.");
            }

            using var sums = new MemoryStream();
            await _releases.DownloadAsync(checksums.Url, sums, MaxChecksumsBytes, cancellationToken).ConfigureAwait(false);
            var expected = FindChecksum(System.Text.Encoding.UTF8.GetString(sums.ToArray()), installer.Name)
                ?? throw new UpdateException($"{GitHubReleases.ChecksumsFileName} has no entry for {installer.Name}.");

            Directory.CreateDirectory(_downloadDirectory);
            foreach (var old in Directory.EnumerateFiles(_downloadDirectory))
            {
                TryDelete(old);
            }

            var target = Path.Combine(_downloadDirectory, Path.GetFileName(installer.Name));
            var partial = target + ".partial";
            try
            {
                string actual;
                var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                await using (file.ConfigureAwait(false))
                {
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var hashing = new HashingStream(file, hash);
                    await _releases.DownloadAsync(installer.Url, hashing, installer.Size, cancellationToken).ConfigureAwait(false);
                    if (file.Length != installer.Size)
                    {
                        throw new UpdateException($"The installer has {file.Length} bytes instead of {installer.Size}.");
                    }

                    actual = Convert.ToHexStringLower(hash.GetHashAndReset());
                }

                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    throw new UpdateException($"SHA256 of {installer.Name} does not match {GitHubReleases.ChecksumsFileName}.");
                }

                File.Move(partial, target, overwrite: true);
            }
            catch
            {
                TryDelete(partial);
                throw;
            }

            if (info.Version >= FirstSignedVersion)
            {
                var problem = _signatures is null ? "no signature verifier" : _signatures.Verify(target);
                if (problem is not null)
                {
                    TryDelete(target);
                    throw new UpdateException($"The installer signature is not valid: {problem}.");
                }
            }

            _log.Info($"Update {info.Version} downloaded and verified: {installer.Name}.");
            return target;
        }
        catch (HttpRequestException ex)
        {
            throw new UpdateException($"Downloading the update failed: {ex.Message}", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Wiersz <c>&lt;sha256&gt;  &lt;plik&gt;</c> albo <c>&lt;sha256&gt; *&lt;plik&gt;</c> (format sha256sum).</summary>
    public static string? FindChecksum(string checksums, string fileName)
    {
        ArgumentNullException.ThrowIfNull(checksums);
        foreach (var raw in checksums.Split('\n'))
        {
            var line = raw.Trim();
            var space = line.IndexOf(' ', StringComparison.Ordinal);
            if (space != 64)
            {
                continue;
            }

            var hash = line[..64];
            var name = line[space..].TrimStart(' ', '*', '\t');
            if (string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase) && hash.All(Uri.IsHexDigit))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }

    private static bool IsDue(UpdateState state, DateTimeOffset now)
    {
        // Zegar cofnięty: zapisany czas z przyszłości nie może blokować sprawdzania.
        if (state.LastCheckUtc is { } check && check <= now && now - check < CheckInterval)
        {
            return false;
        }

        return state.LastAttemptUtc is not { } attempt || attempt > now || now - attempt >= RetryInterval;
    }

    private void Save(UpdateState state)
    {
        try
        {
            _store.Save(state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Could not save the update check state.", ex);
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Debug($"Could not delete {path}: {ex.Message}");
        }
    }

    /// <summary>Zapis z jednoczesnym liczeniem skrótu.</summary>
    private sealed class HashingStream(Stream inner, IncrementalHash hash) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            hash.AppendData(buffer, offset, count);
            inner.Write(buffer, offset, count);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            hash.AppendData(buffer.Span);
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
    }
}
