using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace ImmichWindowsWallpaper.Resources;

/// <summary>
/// Teksty UI z plików .resx: angielski (domyślny) i polski. Język wybiera Windows (bieżąca kultura UI).
/// Nowy tekst trzeba dodać do Strings.resx, Strings.pl.resx i tutaj; test sprawdza kompletność.
/// </summary>
internal static class Strings
{
    private static readonly ResourceManager Manager = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    public static string TrayNextPhoto => Get();

    public static string TrayPause => Get();

    public static string TrayPauseOneHour => Get();

    public static string TrayPauseUntilTomorrow => Get();

    public static string TrayPauseIndefinitely => Get();

    public static string TrayResume => Get();

    public static string TrayRefreshNow => Get();

    public static string TrayExit => Get();

    public static string TooltipPhotosInCache => Get();

    public static string TooltipNoPhotos => Get();

    public static string TooltipSyncing => Get();

    public static string TooltipPausedUntil => Get();

    public static string TooltipPausedIndefinitely => Get();

    public static string SettingsResetTitle => Get();

    public static string SettingsResetMessage => Get();

    public static string StartupErrorMessage => Get();

    public static string ConnectServerLabel => Get();

    public static string ConnectServerExample => Get();

    public static string ConnectModePassword => Get();

    public static string ConnectModeApiKey => Get();

    public static string ConnectEmail => Get();

    public static string ConnectPassword => Get();

    public static string ConnectApiKeyHint => Get();

    public static string ConnectOpenApiKeysPage => Get();

    public static string ConnectConnecting => Get();

    public static string ConnectQuality => Get();

    public static string QualityAuto => Get();

    public static string QualityStandard => Get();

    public static string QualityHigh => Get();

    public static string ConnectCancel => Get();

    public static string ConnectSelectSomething => Get();

    public static string ConnectSaveFailed => Get();

    public static string HttpWarningTitle => Get();

    public static string HttpWarningMessage => Get();

    public static string CertificateTitle => Get();

    public static string CertificateMessage => Get();

    public static string CertificateChangedMessage => Get();

    public static string ErrorInvalidAddress => Get();

    public static string ErrorUnreachable => Get();

    public static string ErrorNotImmich => Get();

    public static string ErrorCertificate => Get();

    public static string ErrorInvalidCredentials => Get();

    public static string ErrorInvalidApiKey => Get();

    public static string ErrorMissingPermission => Get();

    public static string ErrorUnsupportedVersion => Get();

    public static string ErrorServer => Get();

    public static string ErrorUnexpected => Get();

    public static string ErrorNeedCredentials => Get();

    public static string ConnectAddressesLabel => Get();

    public static string AddressColumnName => Get();

    public static string AddressColumnUrl => Get();

    public static string AddressColumnNetwork => Get();

    public static string AddressAnyNetwork => Get();

    public static string AddressAdd => Get();

    public static string AddressEdit => Get();

    public static string AddressRemove => Get();

    public static string AddressUp => Get();

    public static string AddressDown => Get();

    public static string AddressAddCurrentNetwork => Get();

    public static string AddressAnyNetworkButton => Get();

    public static string AddressNetworkHint => Get();

    public static string AddressNeedsNetworkWarning => Get();

    public static string AddressNoNetwork => Get();

    public static string AddressDialogTitle => Get();

    public static string AddressDialogName => Get();

    public static string AddressDialogOk => Get();

    public static string ErrorNoAddresses => Get();

    public static string ConnectSkipMetered => Get();

    public static string TooltipConnected => Get();

    public static string TooltipOffline => Get();

    public static string TooltipConnecting => Get();

    public static string TooltipCheckingConnection => Get();

    public static string TrayPreviousPhoto => Get();

    public static string TrayOpenInImmich => Get();

    public static string TraySkipPhoto => Get();

    public static string TraySettings => Get();

    public static string TrayExitRestore => Get();

    public static string TrayRestoreFailed => Get();

    public static string TrayStatusNotConnected => Get();

    public static string TrayStatusLastSync => Get();

    public static string TrayStatusNeverSynced => Get();

    public static string TrayStatusPhotos => Get();

    public static string WizardTitle => Get();

    public static string WizardStepOf => Get();

    public static string WizardBack => Get();

    public static string WizardNext => Get();

    public static string WizardSkip => Get();

    public static string WizardFinish => Get();

    public static string WizardClose => Get();

    public static string WizardCancel => Get();

    public static string WizardServerTitle => Get();

    public static string WizardServerIntro => Get();

    public static string WizardServerAddressLabel => Get();

    public static string WizardServerAddressHint => Get();

    public static string WizardServerFound => Get();

    public static string WizardSignInTitle => Get();

    public static string WizardSignInIntro => Get();

    public static string WizardAlbumsTitle => Get();

    public static string WizardAlbumsIntro => Get();

    public static string WizardNoAlbums => Get();

    public static string WizardDisplayTitle => Get();

    public static string WizardDisplayIntro => Get();

    public static string WizardDoneTitle => Get();

    public static string WizardDoneDownloading => Get();

    public static string WizardDoneSuccess => Get();

    public static string WizardDoneOffline => Get();

    public static string WizardDoneEmpty => Get();

    public static string WizardDoneSlow => Get();

    public static string WizardTrayHint => Get();

    public static string AlbumsFavorites => Get();

    public static string AlbumsListName => Get();

    public static string AlbumsColumnName => Get();

    public static string AlbumsColumnPhotos => Get();

    public static string AlbumsColumnOwner => Get();

    public static string AlbumsShared => Get();

    public static string DisplayInterval => Get();

    public static string IntervalMinutesFormat => Get();

    public static string IntervalHoursFormat => Get();

    public static string DisplayFit => Get();

    public static string FitFill => Get();

    public static string FitFit => Get();

    public static string FitStretch => Get();

    public static string FitCenter => Get();

    public static string FitSpan => Get();

    public static string DisplayBackground => Get();

    public static string DisplayBackgroundChoose => Get();

    public static string DisplayBackgroundHint => Get();

    public static string DisplayChangeOnStartup => Get();

    public static string DisplayChangeOnUnlock => Get();

    public static string SettingsTitle => Get();

    public static string SettingsTabConnection => Get();

    public static string SettingsTabAlbums => Get();

    public static string SettingsTabDisplay => Get();

    public static string SettingsTabAdvanced => Get();

    public static string SettingsClose => Get();

    public static string SettingsSaved => Get();

    public static string SettingsAccount => Get();

    public static string SettingsAccountSignedIn => Get();

    public static string SettingsAccountSignedOut => Get();

    public static string SettingsSignIn => Get();

    public static string SettingsSignInAgain => Get();

    public static string SettingsSignOut => Get();

    public static string SettingsSignOutConfirm => Get();

    public static string SettingsSignedOutMessage => Get();

    public static string SettingsReloadAlbums => Get();

    public static string SettingsAlbumsLoading => Get();

    public static string SettingsAlbumsSignInFirst => Get();

    public static string SettingsAlbumsMissing => Get();

    public static string SettingsExcludedLabel => Get();

    public static string SettingsRestorePhoto => Get();

    public static string SettingsOpenInImmich => Get();

    public static string AdvancedCache => Get();

    public static string AdvancedCachePhotos => Get();

    public static string AdvancedCacheSize => Get();

    public static string AdvancedCacheHint => Get();

    public static string AdvancedAutostart => Get();

    public static string AdvancedLanguage => Get();

    public static string LanguageSystem => Get();

    public static string AdvancedRestartNow => Get();

    public static string AdvancedTroubleshooting => Get();

    public static string AdvancedExportLogs => Get();

    public static string AdvancedDiagnostics => Get();

    public static string AdvancedOpenDataFolder => Get();

    public static string AdvancedVersion => Get();

    public static string LogExportFilter => Get();

    public static string LogExportDone => Get();

    public static string LogExportFailed => Get();

    public static string AddressColumnResult => Get();

    public static string AddressTest => Get();

    public static string AddressTesting => Get();

    public static string AddressTestOk => Get();

    public static string AddressRemoveConfirm => Get();

    public static string DiagnosticsTitle => Get();

    public static string DiagnosticsCheckNow => Get();

    public static string DiagnosticsCopy => Get();

    public static string NotifyOfflineTitle => Get();

    public static string NotifyOfflineBody => Get();

    public static string NotifyButtonCheckSettings => Get();

    public static string NotifyButtonDontRemind => Get();

    public static string NotifyApiKeyTitle => Get();

    public static string NotifyApiKeyBody => Get();

    public static string NotifyButtonSignIn => Get();

    public static string NotifyAlbumTitle => Get();

    public static string NotifyAlbumBody => Get();

    public static string NotifyButtonChooseAlbum => Get();

    public static string NotifyVersionTitle => Get();

    public static string NotifyVersionBody => Get();

    public static string NotifyVersionUnknown => Get();

    public static string NotifyCertificateTitle => Get();

    public static string NotifyCertificateBody => Get();

    public static string NotifyPausedTitle => Get();

    public static string NotifyPausedSlideshowBody => Get();

    public static string NotifyPausedSpotlightBody => Get();

    public static string NotifyButtonResume => Get();

    public static string NotifyLockedTitle => Get();

    public static string NotifyLockedBody => Get();

    public static string NotifyNotAppliedTitle => Get();

    public static string NotifyNotAppliedBody => Get();

    public static string NotifyNotActivatedHint => Get();

    public static string NotifyUpdateTitle => Get();

    public static string NotifyUpdateBody => Get();

    public static string NotifyButtonInstall => Get();

    public static string NotifyButtonDownload => Get();

    public static string NotifyClickForDetails => Get();

    public static string NotifyUpdateFailed => Get();

    public static string NotifyUpdateDownloading => Get();

    public static string TrayResumeFromConflict => Get();

    public static string TrayInstallUpdate => Get();

    public static string TrayDownloadUpdate => Get();

    public static string TooltipPausedByWindows => Get();

    public static string TooltipWallpaperLocked => Get();

    public static string TooltipKeyRejected => Get();

    public static string TooltipOfflineSince => Get();

    public static string AdvancedNotifications => Get();

    public static string AdvancedNotifyOffline => Get();

    public static string AdvancedNotifyOfflineDays => Get();

    public static string AdvancedCheckUpdates => Get();

    public static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    internal static ResourceManager ResourceManager => Manager;

    private static string Get([CallerMemberName] string name = "") =>
        Manager.GetString(name, CultureInfo.CurrentUICulture) ?? name;
}
