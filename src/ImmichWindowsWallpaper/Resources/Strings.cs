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

    public static string TrayConnect => Get();

    public static string ConnectTitle => Get();

    public static string ConnectServerLabel => Get();

    public static string ConnectServerExample => Get();

    public static string ConnectModePassword => Get();

    public static string ConnectModeApiKey => Get();

    public static string ConnectEmail => Get();

    public static string ConnectPassword => Get();

    public static string ConnectApiKey => Get();

    public static string ConnectApiKeyHint => Get();

    public static string ConnectOpenApiKeysPage => Get();

    public static string ConnectButton => Get();

    public static string ConnectConnecting => Get();

    public static string ConnectFavorites => Get();

    public static string ConnectAlbumItem => Get();

    public static string ConnectAlbumSharedItem => Get();

    public static string ConnectQuality => Get();

    public static string QualityAuto => Get();

    public static string QualityStandard => Get();

    public static string QualityHigh => Get();

    public static string ConnectSave => Get();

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

    public static string ErrorNoAddressAnswers => Get();

    public static string ConnectConnectedVia => Get();

    public static string ConnectSkipMetered => Get();

    public static string TooltipConnected => Get();

    public static string TooltipOffline => Get();

    public static string TooltipConnecting => Get();

    public static string TooltipCheckingConnection => Get();

    public static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    internal static ResourceManager ResourceManager => Manager;

    private static string Get([CallerMemberName] string name = "") =>
        Manager.GetString(name, CultureInfo.CurrentUICulture) ?? name;
}
