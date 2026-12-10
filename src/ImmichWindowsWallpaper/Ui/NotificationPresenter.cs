using System.Xml.Linq;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Wallpaper;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>Treść powiadomienia: tytuł, tekst, przyciski i akcja kliknięcia w samo powiadomienie.</summary>
internal sealed record NotificationContent(
    string Title,
    string Body,
    IReadOnlyList<(string Label, NotificationAction Action)> Buttons,
    NotificationAction ClickAction,
    ToolTipIcon Icon);

/// <summary>
/// OFF-4: natywne powiadomienia Windows (gdy jest skrót w menu Start z identyfikatorem aplikacji), w przeciwnym razie
/// albo przy błędzie dymek ikony w zasobniku. Przyciski natywnych powiadomień to adresy <c>immich-wallpaper:</c>.
/// </summary>
internal sealed class NotificationPresenter(NotifyIcon icon, Func<string> activationToken, IAppLog log)
{
    /// <summary>Akcja kliknięcia w ostatni dymek (dymek nie ma przycisków).</summary>
    public (NotificationAction Action, string? Key) BalloonClick { get; private set; } = (NotificationAction.Diagnostics, null);

    public static NotificationContent Describe(Alert alert, bool canInstallUpdates, bool? windowsActivated)
    {
        ArgumentNullException.ThrowIfNull(alert);
        return alert.Kind switch
        {
            AlertKind.OfflineLong => new(
                Strings.NotifyOfflineTitle,
                Strings.Format(Strings.NotifyOfflineBody, alert.Days, alert.CachedPhotos),
                [(Strings.NotifyButtonCheckSettings, NotificationAction.Settings), (Strings.NotifyButtonDontRemind, NotificationAction.Dismiss)],
                NotificationAction.Diagnostics,
                ToolTipIcon.Info),
            AlertKind.ApiKeyRejected => new(
                Strings.NotifyApiKeyTitle,
                Strings.NotifyApiKeyBody,
                [(Strings.NotifyButtonSignIn, NotificationAction.SignIn)],
                NotificationAction.Diagnostics,
                ToolTipIcon.Warning),
            AlertKind.AlbumUnavailable => new(
                Strings.NotifyAlbumTitle,
                Strings.Format(Strings.NotifyAlbumBody, alert.Detail ?? "1"),
                [(Strings.NotifyButtonChooseAlbum, NotificationAction.Albums)],
                NotificationAction.Diagnostics,
                ToolTipIcon.Warning),
            AlertKind.UnsupportedServerVersion => new(
                Strings.NotifyVersionTitle,
                Strings.Format(Strings.NotifyVersionBody, alert.Detail ?? Strings.NotifyVersionUnknown, ImmichServerVersion.MinimumSupported),
                [],
                NotificationAction.Diagnostics,
                ToolTipIcon.Warning),
            AlertKind.CertificateProblem => new(
                Strings.NotifyCertificateTitle,
                Strings.NotifyCertificateBody,
                [(Strings.NotifyButtonCheckSettings, NotificationAction.Settings)],
                NotificationAction.Diagnostics,
                ToolTipIcon.Warning),
            AlertKind.WallpaperPausedByWindows => new(
                Strings.NotifyPausedTitle,
                alert.Conflict == WallpaperConflict.Spotlight ? Strings.NotifyPausedSpotlightBody : Strings.NotifyPausedSlideshowBody,
                [(Strings.NotifyButtonResume, NotificationAction.Resume)],
                NotificationAction.Diagnostics,
                ToolTipIcon.Info),
            AlertKind.WallpaperLockedByPolicy => new(
                Strings.NotifyLockedTitle,
                Strings.NotifyLockedBody,
                [],
                NotificationAction.Diagnostics,
                ToolTipIcon.Info),
            AlertKind.WallpaperNotApplied => new(
                Strings.NotifyNotAppliedTitle,
                windowsActivated == false ? Strings.NotifyNotAppliedBody + " " + Strings.NotifyNotActivatedHint : Strings.NotifyNotAppliedBody,
                [],
                NotificationAction.Diagnostics,
                ToolTipIcon.Warning),
            AlertKind.UpdateAvailable => new(
                Strings.NotifyUpdateTitle,
                Strings.Format(Strings.NotifyUpdateBody, alert.Detail ?? string.Empty, AppInfo.Version),
                canInstallUpdates
                    ? [(Strings.NotifyButtonInstall, NotificationAction.Install)]
                    : [(Strings.NotifyButtonDownload, NotificationAction.ReleasePage)],
                canInstallUpdates ? NotificationAction.Install : NotificationAction.ReleasePage,
                ToolTipIcon.Info),
            _ => throw new ArgumentOutOfRangeException(nameof(alert), alert.Kind, null),
        };
    }

    /// <summary>XML natywnego powiadomienia (schemat ToastGeneric) z aktywacją przez adres <c>immich-wallpaper:</c>.</summary>
    public static string BuildToastXml(NotificationContent content, string? alertKey, string token)
    {
        ArgumentNullException.ThrowIfNull(content);
        var toast = new XElement(
            "toast",
            new XAttribute("launch", NotificationLinks.Build(content.ClickAction, alertKey, token)),
            new XAttribute("activationType", "protocol"),
            new XElement(
                "visual",
                new XElement(
                    "binding",
                    new XAttribute("template", "ToastGeneric"),
                    new XElement("text", content.Title),
                    new XElement("text", content.Body))));
        if (content.Buttons.Count > 0)
        {
            toast.Add(new XElement(
                "actions",
                content.Buttons.Select(b => new XElement(
                    "action",
                    new XAttribute("content", b.Label),
                    new XAttribute("arguments", NotificationLinks.Build(b.Action, alertKey, token)),
                    new XAttribute("activationType", "protocol")))));
        }

        return toast.ToString(SaveOptions.DisableFormatting);
    }

    public void Show(Alert alert, NotificationContent content)
    {
        ArgumentNullException.ThrowIfNull(alert);
        ArgumentNullException.ThrowIfNull(content);
        if (AppIdentity.HasStartMenuShortcut && TryShowToast(alert, content))
        {
            return;
        }

        // Dymek nie ma przycisków: kliknięcie wykonuje akcję główną (aktualizacja) albo otwiera diagnostykę (OFF-3).
        BalloonClick = (content.ClickAction, alert.Key);
        var hint = content.ClickAction == NotificationAction.Diagnostics ? " " + Strings.NotifyClickForDetails : string.Empty;
        icon.ShowBalloonTip(15_000, content.Title, content.Body + hint, content.Icon);
    }

    private bool TryShowToast(Alert alert, NotificationContent content)
    {
        try
        {
            var setting = ToastInterop.Show(AppIdentity.AppUserModelId, BuildToastXml(content, alert.Key, activationToken()));
            if (setting != ToastInterop.SettingEnabled)
            {
                // Użytkownik albo zasady wyłączyły powiadomienia tej aplikacji: szanujemy to (bez dymka).
                log.Info($"Windows notifications are turned off for this app (setting {setting}); not shown.");
            }

            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException or EntryPointNotFoundException or DllNotFoundException)
        {
            log.Warn($"Windows notification failed; showing a tray balloon instead. {ex.Message}");
            return false;
        }
    }
}
