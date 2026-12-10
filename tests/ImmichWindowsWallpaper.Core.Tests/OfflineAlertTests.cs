using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>
/// M5: scenariusze z tabeli trybu offline (OFF-1, OFF-2) na prawdziwym silniku i udawanym zegarze:
/// uśpienie na wiele dni, restart, zmiana strefy czasu, „Nie przypominaj”, błędy, które same się nie naprawią.
/// </summary>
public sealed class OfflineAlertTests : IAsyncDisposable
{
    private readonly EngineHarness _h = new();
    private readonly FakePhotoSource _source = new("Immich");
    private AlertCenter _alerts;

    public OfflineAlertTests()
    {
        _alerts = new AlertCenter(_h.AlertsFile, _h.Time, _h.Log);
    }

    public ValueTask DisposeAsync() => _h.DisposeAsync();

    private AlertInputs Inputs => AlertInputs.From(_h.Engine!.Status, _h.Settings, null);

    private IReadOnlyList<Alert> Evaluate() => _alerts.Evaluate(Inputs);

    private async Task StartOnlineThenGoOfflineAsync(int photos = 3)
    {
        _source.Add(photos, "p");
        _h.Source = _source;
        await _h.StartAsync();
        Assert.Equal(photos, _h.Cache!.Count);
        Assert.Equal(EngineHarness.T0, _h.Engine!.Status.LastServerContactUtc);
        _source.Unavailable = true;
    }

    private async Task SyncNowAsync()
    {
        _h.Engine!.RequestSync();
        await _h.IdleAsync();
    }

    [Fact]
    public async Task OfflineTable_Under24Hours_NoNotificationAndNoGrayDot()
    {
        await StartOnlineThenGoOfflineAsync();

        await _h.AdvanceAsync(TimeSpan.FromHours(7));

        Assert.Equal(SourceProblem.Unreachable, _h.Engine!.Status.Health.Problem);
        Assert.Equal(TimeSpan.FromHours(7), AlertPolicy.OfflineFor(Inputs, _h.Time.GetUtcNow()));
        Assert.False(AlertPolicy.ShowOfflineIndicator(Inputs, _h.Time.GetUtcNow()));
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OfflineTable_After24Hours_GrayDotButNoNotification()
    {
        await StartOnlineThenGoOfflineAsync();

        await _h.AdvanceAsync(TimeSpan.FromHours(25));

        Assert.True(AlertPolicy.ShowOfflineIndicator(Inputs, _h.Time.GetUtcNow()));
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OfflineTable_After7Days_NotifiesOnce_ThenAtMostOnceEvery7Days()
    {
        await StartOnlineThenGoOfflineAsync(photos: 4);

        await _h.AdvanceAsync(TimeSpan.FromDays(7));
        var alert = Assert.Single(Evaluate());
        Assert.Equal(AlertKind.OfflineLong, alert.Kind);
        Assert.Equal(7, alert.Days);
        Assert.Equal(4, alert.CachedPhotos);

        Assert.Empty(Evaluate());
        await _h.AdvanceAsync(TimeSpan.FromDays(3));
        Assert.Empty(Evaluate());
        await _h.AdvanceAsync(TimeSpan.FromDays(4));
        Assert.Equal(14, Assert.Single(Evaluate()).Days);
    }

    [Fact]
    public async Task OFF1_RestartDoesNotResetTheOfflineCounter()
    {
        await StartOnlineThenGoOfflineAsync();
        await _h.AdvanceAsync(TimeSpan.FromDays(4));
        Assert.Empty(Evaluate());

        await _h.RestartAsync();
        _alerts = new AlertCenter(_h.AlertsFile, _h.Time, _h.Log);
        Assert.Equal(EngineHarness.T0, _h.Engine!.Status.LastServerContactUtc);

        await _h.AdvanceAsync(TimeSpan.FromDays(3));
        Assert.Equal(7, Assert.Single(Evaluate()).Days);
    }

    [Fact]
    public async Task OFF2_RestartDoesNotRepeatANotificationShownBefore()
    {
        await StartOnlineThenGoOfflineAsync();
        await _h.AdvanceAsync(TimeSpan.FromDays(8));
        Assert.Single(Evaluate());

        await _h.RestartAsync();
        _alerts = new AlertCenter(_h.AlertsFile, _h.Time, _h.Log);
        await _h.AdvanceAsync(TimeSpan.FromHours(2));

        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task WP2_SleepForManyDays_GivesOneNotification()
    {
        await StartOnlineThenGoOfflineAsync();

        await _h.AdvanceAsync(TimeSpan.FromDays(30));

        Assert.Equal(30, Assert.Single(Evaluate()).Days);
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OFF2_DontRemind_SilencesUntilConnectionIsBackAndLostAgain()
    {
        await StartOnlineThenGoOfflineAsync();
        await _h.AdvanceAsync(TimeSpan.FromDays(7));
        var alert = Assert.Single(Evaluate());

        _alerts.Dismiss(alert.Key);
        await _h.AdvanceAsync(TimeSpan.FromDays(7));
        Assert.Empty(Evaluate());
        await _h.RestartAsync();
        _alerts = new AlertCenter(_h.AlertsFile, _h.Time, _h.Log);
        await _h.AdvanceAsync(TimeSpan.FromDays(7));
        Assert.Empty(Evaluate());

        _source.Unavailable = false;
        await SyncNowAsync();
        Assert.Equal(SourceProblem.None, _h.Engine!.Status.Health.Problem);
        Assert.Empty(Evaluate());

        _source.Unavailable = true;
        await _h.AdvanceAsync(TimeSpan.FromDays(7));
        Assert.Equal(AlertKind.OfflineLong, Assert.Single(Evaluate()).Kind);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(30, 30)]
    public async Task OfflineTable_ThresholdIsConfigurable(int days, int notifiedAfterDays)
    {
        _h.Settings = new AppSettings { OfflineNotifyDays = days };
        await StartOnlineThenGoOfflineAsync();

        await _h.AdvanceAsync(TimeSpan.FromDays(notifiedAfterDays) - TimeSpan.FromHours(1));
        Assert.Empty(Evaluate());
        await _h.AdvanceAsync(TimeSpan.FromHours(1));
        Assert.Equal(notifiedAfterDays, Assert.Single(Evaluate()).Days);
    }

    [Fact]
    public async Task OfflineTable_ThresholdOff_NeverNotifies_ButKeepsTheGrayDot()
    {
        _h.Settings = new AppSettings { OfflineNotifyDays = 0 };
        await StartOnlineThenGoOfflineAsync();

        await _h.AdvanceAsync(TimeSpan.FromDays(60));

        Assert.Empty(Evaluate());
        Assert.True(AlertPolicy.ShowOfflineIndicator(Inputs, _h.Time.GetUtcNow()));
    }

    [Fact]
    public async Task OFF1_TimeZoneChange_DoesNotChangeTheOfflineCounter()
    {
        await StartOnlineThenGoOfflineAsync();
        await _h.AdvanceAsync(TimeSpan.FromDays(6));
        Assert.Empty(Evaluate());

        _h.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+14", TimeSpan.FromHours(14), "UTC+14", "UTC+14"));
        await _h.AdvanceAsync(TimeSpan.FromHours(23));
        Assert.Empty(Evaluate());

        await _h.AdvanceAsync(TimeSpan.FromHours(1));
        Assert.Equal(7, Assert.Single(Evaluate()).Days);
    }

    [Fact]
    public async Task OfflineTable_ApiKeyRejectedTwiceInARow_NotifiesImmediately()
    {
        await StartOnlineThenGoOfflineAsync();
        _source.Problem = SourceProblem.AuthRejected;
        await _h.AdvanceAsync(TimeSpan.FromMinutes(1));

        await SyncNowAsync();
        Assert.Equal(1, _h.Engine!.Status.Health.ConsecutiveAuthFailures);
        Assert.Empty(Evaluate());

        await _h.AdvanceAsync(WallpaperEngine.SyncRetryInterval);
        Assert.Equal(2, _h.Engine.Status.Health.ConsecutiveAuthFailures);
        Assert.Equal(AlertKind.ApiKeyRejected, Assert.Single(Evaluate()).Kind);

        // Klucz odrzucony to nie brak połączenia: po 7 dniach nie ma powiadomienia „offline”.
        await _h.AdvanceAsync(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        Assert.Empty(Evaluate());
        Assert.False(AlertPolicy.ShowOfflineIndicator(Inputs, _h.Time.GetUtcNow()));
    }

    [Fact]
    public async Task OfflineTable_ApiKeyFixed_ResetsTheRejectionCounter()
    {
        await StartOnlineThenGoOfflineAsync();
        _source.Problem = SourceProblem.AuthRejected;
        await SyncNowAsync();

        _source.Unavailable = false;
        await SyncNowAsync();
        _source.Unavailable = true;
        await SyncNowAsync();

        Assert.Equal(1, _h.Engine!.Status.Health.ConsecutiveAuthFailures);
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OfflineTable_SignInAgain_NewKeyClearsTheProblem()
    {
        await StartOnlineThenGoOfflineAsync();
        _source.Problem = SourceProblem.AuthRejected;
        await SyncNowAsync();
        await SyncNowAsync();
        Assert.Single(Evaluate());

        var renewed = new FakePhotoSource("Immich");
        renewed.Add(3, "p");
        await _h.Engine!.ReconfigureAsync(_h.Settings, renewed);
        await _h.IdleAsync();

        Assert.Equal(SourceHealth.Healthy.Problem, _h.Engine.Status.Health.Problem);
        Assert.Equal(0, _h.Engine.Status.Health.ConsecutiveAuthFailures);
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OfflineTable_AlbumRemoved_NotifiesImmediately_AndAgainForAnotherAlbum()
    {
        _source.Add(3, "p");
        _h.Source = _source;
        await _h.StartAsync();
        Assert.Empty(Evaluate());

        _source.MissingCollections.Add("00000000-0000-4000-8000-000000000001");
        await SyncNowAsync();
        var alert = Assert.Single(Evaluate());
        Assert.Equal(AlertKind.AlbumUnavailable, alert.Kind);
        Assert.Equal("1", alert.Detail);
        Assert.Empty(Evaluate());

        _source.MissingCollections.Add("00000000-0000-4000-8000-000000000002");
        await SyncNowAsync();
        Assert.Equal("2", Assert.Single(Evaluate()).Detail);

        _source.MissingCollections.Clear();
        await SyncNowAsync();
        Assert.Empty(_h.Engine!.Status.Health.UnavailableCollections);
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OfflineTable_AlbumRemoved_StaysReportedWhileTheServerIsOffline()
    {
        _source.Add(3, "p");
        _source.MissingCollections.Add("00000000-0000-4000-8000-000000000001");
        _h.Source = _source;
        await _h.StartAsync();
        Assert.Single(Evaluate());

        _source.Unavailable = true;
        await SyncNowAsync();

        Assert.Single(_h.Engine!.Status.Health.UnavailableCollections);
        Assert.Empty(Evaluate());
    }

    [Fact]
    public async Task OfflineTable_UnsupportedServerVersion_NotifiesImmediately()
    {
        await StartOnlineThenGoOfflineAsync();
        _source.Problem = SourceProblem.UnsupportedVersion;
        _source.ProblemDetail = "1.120.0";

        await SyncNowAsync();

        var alert = Assert.Single(Evaluate());
        Assert.Equal(AlertKind.UnsupportedServerVersion, alert.Kind);
        Assert.Equal("1.120.0", alert.Detail);
    }

    [Fact]
    public async Task OfflineTable_ChangedCertificate_NotifiesImmediately()
    {
        await StartOnlineThenGoOfflineAsync();
        _source.Problem = SourceProblem.Certificate;

        await SyncNowAsync();

        Assert.Equal(AlertKind.CertificateProblem, Assert.Single(Evaluate()).Kind);
    }

    [Fact]
    public async Task OfflineTable_NeverConnected_CountsFromTheFirstFailedAttempt()
    {
        _source.Add(3, "p");
        _source.Unavailable = true;
        _h.Source = _source;
        await _h.StartAsync();

        Assert.Null(_h.Engine!.Status.LastServerContactUtc);
        await _h.AdvanceAsync(TimeSpan.FromDays(7));

        Assert.Equal(7, Assert.Single(Evaluate()).Days);
    }

    [Fact]
    public async Task OfflineTable_NoSource_NoOfflineNotifications()
    {
        await _h.StartAsync();

        await _h.AdvanceAsync(TimeSpan.FromDays(30));

        Assert.Empty(Evaluate());
        Assert.Null(AlertPolicy.OfflineFor(Inputs, _h.Time.GetUtcNow()));
    }

    [Fact]
    public async Task OFF1_DownloadsBlockedOnMeteredConnection_IsNotOffline()
    {
        _h.DownloadConditions = new BlockingConditions();
        _source.Add(3, "p");
        _h.Source = _source;
        await _h.StartAsync();

        await _h.AdvanceAsync(TimeSpan.FromDays(8));

        Assert.True(_h.Engine!.Status.LastServerContactUtc > EngineHarness.T0.AddDays(7));
        Assert.Equal(SourceProblem.None, _h.Engine!.Status.Health.Problem);
        Assert.Empty(Evaluate());
    }

    private sealed class BlockingConditions : IDownloadConditions
    {
        public string? GetBlockingReason() => "metered connection";
    }
}
