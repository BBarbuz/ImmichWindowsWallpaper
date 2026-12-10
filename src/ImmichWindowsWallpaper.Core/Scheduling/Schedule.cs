using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Scheduling;

/// <summary>Zdarzenie, po którym harmonogram sprawdza termin zmiany.</summary>
public enum ScheduleTrigger
{
    Startup,
    Timer,
    Resume,
    Unlock,
    TimeChanged,
    SettingsChanged,
}

/// <param name="ChangeNow">Czy zmienić tapetę teraz.</param>
/// <param name="NextDueUtc">Kiedy sprawdzić ponownie; null = bez terminu (pauza do odwołania).</param>
public readonly record struct ScheduleDecision(bool ChangeNow, DateTimeOffset? NextDueUtc);

/// <summary>
/// Harmonogram jako czysta funkcja zapisanego czasu ostatniej zmiany (WP-1, WP-2, WP-8), a nie długo działający licznik.
/// Po dowolnie długiej przerwie (uśpienie, hibernacja, restart) daje co najwyżej jedną zmianę, bez nadrabiania.
/// Wszystkie czasy są w UTC, więc zmiana strefy czasowej ani czasu letniego nie przesuwa terminu.
/// </summary>
public static class Schedule
{
    /// <summary>Timery potrafią zadziałać minimalnie przed terminem; taka różnica nie może przesunąć zmiany o cały interwał.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1);

    public static ScheduleDecision Evaluate(
        DateTimeOffset nowUtc,
        DateTimeOffset? lastChangeUtc,
        TimeSpan interval,
        PauseState pause,
        ScheduleTrigger trigger,
        bool changeOnStartup,
        bool changeOnUnlock)
    {
        ArgumentNullException.ThrowIfNull(pause);
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "Interval must be positive.");
        }

        if (pause.IsActive(nowUtc))
        {
            return new(false, pause.Kind == PauseKind.Until ? pause.UntilUtc : null);
        }

        var forced = lastChangeUtc is null
            || (trigger == ScheduleTrigger.Startup && changeOnStartup)
            || (trigger == ScheduleTrigger.Unlock && changeOnUnlock);

        if (forced)
        {
            return new(true, nowUtc + interval);
        }

        var due = NormalizeLastChange(nowUtc, lastChangeUtc!.Value) + interval;
        return nowUtc + Tolerance >= due ? new(true, nowUtc + interval) : new(false, due);
    }

    /// <summary>
    /// Czas ostatniej zmiany „z przyszłości” (zegar cofnięty ręcznie lub przez synchronizację) jest traktowany jak „teraz”,
    /// żeby rotacja nie zamarła na czas cofnięcia zegara.
    /// </summary>
    public static DateTimeOffset NormalizeLastChange(DateTimeOffset nowUtc, DateTimeOffset lastChangeUtc) =>
        lastChangeUtc > nowUtc ? nowUtc : lastChangeUtc;
}
