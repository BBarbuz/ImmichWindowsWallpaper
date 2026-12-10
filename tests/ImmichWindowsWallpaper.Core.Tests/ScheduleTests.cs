using ImmichWindowsWallpaper.Core.Scheduling;
using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class ScheduleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    private static ScheduleDecision Evaluate(
        DateTimeOffset now,
        DateTimeOffset? last,
        PauseState? pause = null,
        ScheduleTrigger trigger = ScheduleTrigger.Timer,
        bool onStartup = false,
        bool onUnlock = false,
        TimeSpan? interval = null) =>
        Schedule.Evaluate(now, last, interval ?? Interval, pause ?? PauseState.None, trigger, onStartup, onUnlock);

    [Fact]
    public void WP1_BeforeDue_DoesNotChange_AndReportsDueTime()
    {
        var decision = Evaluate(T0.AddMinutes(10), T0);

        Assert.False(decision.ChangeNow);
        Assert.Equal(T0 + Interval, decision.NextDueUtc);
    }

    [Fact]
    public void WP1_AtDue_Changes_AndNextDueIsOneIntervalFromNow()
    {
        var now = T0 + Interval;

        var decision = Evaluate(now, T0);

        Assert.True(decision.ChangeNow);
        Assert.Equal(now + Interval, decision.NextDueUtc);
    }

    [Fact]
    public void WP1_TimerFiringSlightlyEarly_StillChanges()
    {
        var decision = Evaluate(T0 + Interval - TimeSpan.FromMilliseconds(500), T0);

        Assert.True(decision.ChangeNow);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(24 * 60)]
    public void WP1_IntervalLimits_AreHonoured(int minutes)
    {
        var interval = TimeSpan.FromMinutes(minutes);

        Assert.False(Evaluate(T0 + interval - TimeSpan.FromSeconds(5), T0, interval: interval).ChangeNow);
        Assert.True(Evaluate(T0 + interval, T0, interval: interval).ChangeNow);
    }

    [Fact]
    public void WP2_AfterSleepingThreeDays_ChangesOnce_WithoutCatchingUp()
    {
        var wake = T0.AddDays(3);

        var decision = Evaluate(wake, T0, trigger: ScheduleTrigger.Resume);

        Assert.True(decision.ChangeNow);
        Assert.Equal(wake + Interval, decision.NextDueUtc);

        // Po jednej zmianie (ostatnia zmiana = teraz) nie ma kolejnej do nadrobienia.
        Assert.False(Evaluate(wake, wake, trigger: ScheduleTrigger.Resume).ChangeNow);
    }

    [Fact]
    public void WP2_FirstRun_WithoutPreviousChange_Changes()
    {
        Assert.True(Evaluate(T0, last: null, trigger: ScheduleTrigger.Startup).ChangeNow);
    }

    [Fact]
    public void WP2_RestartBeforeDue_KeepsCurrentWallpaper()
    {
        Assert.False(Evaluate(T0.AddMinutes(5), T0, trigger: ScheduleTrigger.Startup).ChangeNow);
    }

    [Fact]
    public void WP1_ChangeOnStartup_ChangesEvenBeforeDue()
    {
        Assert.True(Evaluate(T0.AddMinutes(5), T0, trigger: ScheduleTrigger.Startup, onStartup: true).ChangeNow);
        Assert.False(Evaluate(T0.AddMinutes(5), T0, trigger: ScheduleTrigger.Resume, onStartup: true).ChangeNow);
    }

    [Fact]
    public void WP1_ChangeOnUnlock_ChangesEvenBeforeDue()
    {
        Assert.True(Evaluate(T0.AddMinutes(5), T0, trigger: ScheduleTrigger.Unlock, onUnlock: true).ChangeNow);
        Assert.False(Evaluate(T0.AddMinutes(5), T0, trigger: ScheduleTrigger.Unlock, onUnlock: false).ChangeNow);
    }

    [Fact]
    public void WP2_ClockMovedBack_DoesNotFreezeRotation()
    {
        // Zapisana ostatnia zmiana jest 2 dni „w przyszłości”: traktujemy ją jak teraz.
        var now = T0;
        var lastFromFuture = T0.AddDays(2);

        Assert.Equal(now, Schedule.NormalizeLastChange(now, lastFromFuture));
        Assert.Equal(now + Interval, Evaluate(now, lastFromFuture).NextDueUtc);
    }

    [Fact]
    public void WP2_TimeZoneChange_DoesNotMoveDueTime()
    {
        // Czasy są w UTC; te same chwile wyrażone w innej strefie dają tę samą decyzję.
        var last = T0.ToOffset(TimeSpan.FromHours(1));
        var now = T0.AddMinutes(20).ToOffset(TimeSpan.FromHours(10));

        var decision = Evaluate(now, last);

        Assert.False(decision.ChangeNow);
        Assert.Equal(T0 + Interval, decision.NextDueUtc);
    }

    [Fact]
    public void WP8_Paused_DoesNotChange_AndWakesWhenPauseEnds()
    {
        var pause = PauseState.For(T0, TimeSpan.FromHours(1));

        var decision = Evaluate(T0.AddMinutes(30), T0.AddHours(-2), pause);

        Assert.False(decision.ChangeNow);
        Assert.Equal(T0.AddHours(1), decision.NextDueUtc);
    }

    [Fact]
    public void WP8_PausedIndefinitely_HasNoDueTime_EvenOnStartupWithChangeOnStartup()
    {
        var decision = Evaluate(T0.AddDays(10), T0, PauseState.Indefinite, ScheduleTrigger.Startup, onStartup: true);

        Assert.False(decision.ChangeNow);
        Assert.Null(decision.NextDueUtc);
    }

    [Fact]
    public void WP8_PauseExpired_ChangesOnceWhenDue()
    {
        var pause = PauseState.For(T0, TimeSpan.FromHours(1));

        Assert.True(Evaluate(T0.AddHours(1), T0, pause).ChangeNow);
    }

    [Fact]
    public void WP8_UntilTomorrow_EndsAtNextLocalMidnight()
    {
        var warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        var now = new DateTimeOffset(2026, 12, 10, 22, 30, 0, TimeSpan.Zero); // 23:30 w Warszawie (UTC+1)

        var pause = PauseState.UntilTomorrow(now, warsaw);

        Assert.Equal(PauseKind.Until, pause.Kind);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 23, 0, 0, TimeSpan.Zero), pause.UntilUtc);
        Assert.True(pause.IsActive(now));
        Assert.False(pause.IsActive(pause.UntilUtc!.Value));
    }

    [Fact]
    public void WP8_UntilTomorrow_AcrossDaylightSavingChange_UsesNewOffset()
    {
        var warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        var now = new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.Zero); // dzień przed zmianą na czas letni

        var pause = PauseState.UntilTomorrow(now, warsaw);

        // Północ 29 marca jest jeszcze w czasie zimowym (UTC+1); zmiana jest o 2:00.
        Assert.Equal(new DateTimeOffset(2026, 3, 28, 23, 0, 0, TimeSpan.Zero), pause.UntilUtc);
    }

    [Fact]
    public void WP8_UntilTomorrow_WhenMidnightDoesNotExist_UsesFirstValidTime()
    {
        // Strefa, w której czas letni zaczyna się o północy (jak dawniej w Brazylii): godzina 0:00–1:00 nie istnieje.
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2000, 1, 1),
            DateTime.MaxValue.Date,
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 0, 0, 0), 11, 1, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 0, 0, 0), 2, 3, DayOfWeek.Sunday));
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test/MidnightDst", TimeSpan.FromHours(-3), "Test", "Test", "Test DST", [rule]);

        // Sobota 31 października 2026, 22:00 czasu lokalnego (UTC-3); w niedzielę 1 listopada o 0:00 zegar przeskakuje na 1:00.
        var now = new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.FromHours(-3)).ToUniversalTime();

        var pause = PauseState.UntilTomorrow(now, zone);

        // 1:00 czasu letniego (UTC-2) = 3:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero), pause.UntilUtc);
    }
}
