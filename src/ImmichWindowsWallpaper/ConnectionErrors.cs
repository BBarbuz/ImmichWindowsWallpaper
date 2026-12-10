using System.Globalization;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper;

/// <summary>CON-4: komunikat dla użytkownika mówiący, co poprawić.</summary>
internal static class ConnectionErrors
{
    public static string Describe(ImmichException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Kind switch
        {
            ImmichErrorKind.InvalidAddress => Strings.ErrorInvalidAddress,
            ImmichErrorKind.Unreachable => Strings.ErrorUnreachable,
            ImmichErrorKind.NotImmich => Strings.ErrorNotImmich,
            ImmichErrorKind.CertificateUntrusted or ImmichErrorKind.CertificateChanged => Strings.ErrorCertificate,
            ImmichErrorKind.InvalidCredentials => Strings.ErrorInvalidCredentials,
            ImmichErrorKind.InvalidApiKey => Strings.ErrorInvalidApiKey,
            ImmichErrorKind.MissingPermission => Strings.Format(
                Strings.ErrorMissingPermission,
                error.MissingPermissions.Count > 0 ? string.Join(", ", error.MissingPermissions) : string.Join(", ", ImmichConnector.RequiredPermissions)),
            ImmichErrorKind.UnsupportedVersion => Strings.Format(
                Strings.ErrorUnsupportedVersion,
                error.ServerVersion?.ToString() ?? "?",
                ImmichServerVersion.MinimumSupported),
            ImmichErrorKind.ServerError => Strings.ErrorServer,
            _ => Strings.Format(Strings.ErrorUnexpected, error.Message),
        };
    }

    /// <summary>CON-6: pytanie o zaufanie z odciskiem certyfikatu.</summary>
    public static string DescribeCertificate(ServerCertificateInfo certificate, bool changed)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Strings.Format(
            changed ? Strings.CertificateChangedMessage : Strings.CertificateMessage,
            certificate.Endpoint,
            certificate.Subject,
            certificate.Issuer,
            certificate.NotAfter.ToLocalTime().ToString("d", CultureInfo.CurrentCulture),
            certificate.FormattedSha256);
    }
}
