using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Notifications;

/// <summary>
/// Tabela trybu offline, OFF-1, OFF-2: kiedy pokazać powiadomienie. Krótki brak serwera jest niewidoczny; użytkownik
/// dowiaduje się dopiero po kilku dniach bez połączenia albo o błędzie, który sam się nie naprawi.
/// To samo powiadomienie najwyżej raz na 7 dni; po „Nie przypominaj” dopiero w kolejnym epizodzie
/// (np. po odzyskaniu i ponownej utracie połączenia). Czysta logika na podanym czasie, bez zegara i plików.
/// </summary>
public static class AlertPolicy
{
    /// <summary>OFF-2: odstęp między powtórzeniami tego samego powiadomienia.</summary>
    public static readonly TimeSpan RepeatInterval = TimeSpan.FromDays(7);

    /// <summary>Wiersz tabeli: podpowiedź „Offline” przez pierwszą dobę, potem szara kropka na ikonie.</summary>
    public static readonly TimeSpan OfflineIndicatorAfter = TimeSpan.FromHours(24);

    /// <summary>Tabela trybu offline: klucz API musi zostać odrzucony tyle razy z rzędu.</summary>
    public const int AuthFailuresBeforeAlert = 2;

    /// <summary>Wpisy nieaktywne dłużej niż tyle są usuwane z <c>alerts.json</c>.</summary>
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromDays(60);

    /// <summary>Czas bez połączenia z serwerem; null, gdy połączenie działa albo źródła nie ma.</summary>
    public static TimeSpan? OfflineFor(AlertInputs inputs, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!inputs.HasSource || inputs.Health.Problem != SourceProblem.Unreachable)
        {
            return null;
        }

        var since = inputs.LastServerContactUtc ?? inputs.Health.ProblemSinceUtc ?? nowUtc;
        var offline = nowUtc - since;
        return offline < TimeSpan.Zero ? TimeSpan.Zero : offline;
    }

    /// <summary>Wiersz „≥ 24 h”: ikona w zasobniku z szarą kropką.</summary>
    public static bool ShowOfflineIndicator(AlertInputs inputs, DateTimeOffset nowUtc) =>
        OfflineFor(inputs, nowUtc) >= OfflineIndicatorAfter;

    /// <summary>
    /// Wylicza powiadomienia do pokazania teraz i aktualizuje <paramref name="state"/>.
    /// Zwraca true w <paramref name="changed"/>, gdy stan trzeba zapisać.
    /// </summary>
    public static IReadOnlyList<Alert> Evaluate(AlertState state, AlertInputs inputs, DateTimeOffset nowUtc, out bool changed)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(inputs);
        state.Alerts ??= new Dictionary<string, AlertRecord>(StringComparer.Ordinal);

        changed = false;
        var candidates = Candidates(inputs, nowUtc);
        var activeKeys = candidates.Where(c => c.EpisodeActive).Select(c => c.Alert.Key).ToHashSet(StringComparer.Ordinal);

        // Koniec epizodu: problem minął, więc „Nie przypominaj” przestaje obowiązywać.
        foreach (var (key, record) in state.Alerts)
        {
            if (record.Active && !activeKeys.Contains(key))
            {
                record.Active = false;
                record.Dismissed = false;
                record.ShownInEpisode = false;
                changed = true;
            }
        }

        var show = new List<Alert>();
        foreach (var candidate in candidates.Where(c => c.EpisodeActive))
        {
            if (!state.Alerts.TryGetValue(candidate.Alert.Key, out var record))
            {
                record = new AlertRecord();
                state.Alerts[candidate.Alert.Key] = record;
                changed = true;
            }

            if (!record.Active)
            {
                record.Active = true;
                changed = true;
            }

            // Zegar cofnięty: zapisany czas z przyszłości traktujemy jak „teraz”, żeby nie blokował na zawsze.
            if (record.LastShownUtc is { } shown && shown > nowUtc)
            {
                record.LastShownUtc = nowUtc;
                changed = true;
            }

            if (!candidate.Due || record.Dismissed)
            {
                continue;
            }

            // OFF-2: najwyżej raz na 7 dni, także w nowym epizodzie; w trwającym epizodzie tylko rodzaje z powtórzeniami.
            var allowed = record.LastShownUtc is not { } last
                || (nowUtc - last >= RepeatInterval && (candidate.Repeats || !record.ShownInEpisode));
            if (allowed)
            {
                record.LastShownUtc = nowUtc;
                record.ShownInEpisode = true;
                changed = true;
                show.Add(candidate.Alert);
            }
        }

        foreach (var key in state.Alerts
                     .Where(p => !p.Value.Active && (p.Value.LastShownUtc is not { } t || nowUtc - t > ForgetAfter))
                     .Select(p => p.Key)
                     .ToList())
        {
            state.Alerts.Remove(key);
            changed = true;
        }

        return show;
    }

    /// <summary>„Nie przypominaj”: do końca bieżącego epizodu.</summary>
    public static bool Dismiss(AlertState state, string key)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Alerts ??= new Dictionary<string, AlertRecord>(StringComparer.Ordinal);
        if (!state.Alerts.TryGetValue(key, out var record))
        {
            record = new AlertRecord { Active = true };
            state.Alerts[key] = record;
        }

        if (record.Dismissed)
        {
            return false;
        }

        record.Dismissed = true;
        return true;
    }

    private static List<Candidate> Candidates(AlertInputs inputs, DateTimeOffset nowUtc)
    {
        var list = new List<Candidate>();
        var health = inputs.Health;

        if (inputs.HasSource)
        {
            var offline = OfflineFor(inputs, nowUtc);
            var threshold = TimeSpan.FromDays(inputs.OfflineNotifyDays);
            list.Add(new Candidate(
                new Alert(AlertKind.OfflineLong, "offline")
                {
                    Days = offline is { } o ? (int)o.TotalDays : 0,
                    CachedPhotos = inputs.CachedPhotos,
                },
                EpisodeActive: offline is not null,
                Due: offline is { } span && inputs.OfflineNotifyDays > 0 && span >= threshold,
                Repeats: true));

            var rejected = health.Problem == SourceProblem.AuthRejected;
            list.Add(new Candidate(
                new Alert(AlertKind.ApiKeyRejected, "api-key"),
                EpisodeActive: rejected,
                Due: rejected && health.ConsecutiveAuthFailures >= AuthFailuresBeforeAlert,
                Repeats: true));

            var albums = health.UnavailableCollections;
            if (albums.Count > 0)
            {
                // Każdy zestaw brakujących albumów to osobne powiadomienie: kolejny usunięty album też jest zgłaszany.
                var key = "albums:" + string.Join(',', albums.Order(StringComparer.Ordinal));
                list.Add(new Candidate(
                    new Alert(AlertKind.AlbumUnavailable, key) { Detail = albums.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    EpisodeActive: true,
                    Due: true,
                    Repeats: true));
            }

            var version = health.Problem == SourceProblem.UnsupportedVersion;
            list.Add(new Candidate(
                new Alert(AlertKind.UnsupportedServerVersion, "server-version") { Detail = health.Detail },
                EpisodeActive: version,
                Due: version,
                Repeats: true));

            var certificate = health.Problem == SourceProblem.Certificate;
            list.Add(new Candidate(
                new Alert(AlertKind.CertificateProblem, "certificate"),
                EpisodeActive: certificate,
                Due: certificate,
                Repeats: true));
        }

        var paused = inputs.ConflictPaused && inputs.Conflict is WallpaperConflict.Slideshow or WallpaperConflict.Spotlight;
        list.Add(new Candidate(
            new Alert(AlertKind.WallpaperPausedByWindows, "conflict-paused") { Conflict = inputs.Conflict },
            EpisodeActive: paused,
            Due: paused,
            Repeats: false));

        var locked = inputs.Conflict == WallpaperConflict.PolicyLocked;
        list.Add(new Candidate(new Alert(AlertKind.WallpaperLockedByPolicy, "conflict-policy"), locked, locked, Repeats: true));

        var notApplied = inputs.Conflict == WallpaperConflict.NotApplied;
        list.Add(new Candidate(new Alert(AlertKind.WallpaperNotApplied, "conflict-not-applied"), notApplied, notApplied, Repeats: true));

        if (inputs.AvailableUpdateVersion is { Length: > 0 } update)
        {
            // UPD-1: „dyskretne”: raz na wersję, bez powtórzeń (wersja zostaje też w menu zasobnika).
            list.Add(new Candidate(new Alert(AlertKind.UpdateAvailable, "update:" + update) { Detail = update }, true, true, Repeats: false));
        }

        return list;
    }

    private sealed record Candidate(Alert Alert, bool EpisodeActive, bool Due, bool Repeats);
}
