using System.ComponentModel;
using System.Diagnostics;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>Wspólne elementy okien: podpisy, podpowiedzi, kolory zależne od motywu, otwieranie przeglądarki.</summary>
internal static class UiKit
{
    /// <summary>Wymiary czcionki projektowej (Segoe UI 9 pt przy 96 DPI): podstawa skalowania High-DPI w trybie Font.</summary>
    public static readonly SizeF DesignFontDimensions = new(7F, 15F);

    public static Color ErrorColor => Application.IsDarkModeEnabled ? Color.FromArgb(0xFF, 0x99, 0x99) : Color.Firebrick;

    public static Color WarningColor => Application.IsDarkModeEnabled ? Color.FromArgb(0xFF, 0xC8, 0x6E) : Color.FromArgb(0xB3, 0x5A, 0x00);

    public static Color SuccessColor => Application.IsDarkModeEnabled ? Color.FromArgb(0x8C, 0xE0, 0x8C) : Color.ForestGreen;

    public static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 10, 3, 3) };

    public static Label Title(string text, Font baseFont) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font(baseFont.FontFamily, baseFont.Size * 1.5f, FontStyle.Regular),
        Margin = new Padding(3, 0, 3, 10),
    };

    public static Label Hint(string text, int maxWidth) =>
        new() { Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(maxWidth, 0), Margin = new Padding(3, 2, 3, 6) };

    public static Label Status(int maxWidth) => new() { AutoSize = true, MaximumSize = new Size(maxWidth, 0), Margin = new Padding(3, 6, 3, 3) };

    public static void ShowStatus(Label label, string text, StatusKind kind = StatusKind.Info)
    {
        ArgumentNullException.ThrowIfNull(label);
        label.Text = text;
        label.ForeColor = kind switch
        {
            StatusKind.Error => ErrorColor,
            StatusKind.Warning => WarningColor,
            StatusKind.Success => SuccessColor,
            _ => SystemColors.ControlText,
        };
    }

    /// <summary>Otwiera adres w domyślnej przeglądarce; błąd tylko w logu.</summary>
    public static void OpenInBrowser(Uri uri, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(uri);
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            log.Warn($"Opening the browser failed: {ex.Message}");
        }
    }

    /// <summary>Otwiera folder w Eksploratorze.</summary>
    public static void OpenFolder(string path, IAppLog log)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            log.Warn($"Opening the folder failed: {ex.Message}");
        }
    }

    /// <summary>
    /// CON-6: wykonuje akcję; gdy serwer ma niezaufany albo zmieniony certyfikat, pyta użytkownika (z odciskiem)
    /// i po zgodzie powtarza akcję.
    /// </summary>
    public static async Task<T> WithCertificateTrustAsync<T>(IWin32Window owner, AppHost host, Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(action);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await action().ConfigureAwait(true);
            }
            catch (ImmichException ex) when (ex.Certificate is { } certificate && attempt < 2 && AskTrust(owner, certificate, ex.Kind == ImmichErrorKind.CertificateChanged))
            {
                host.Trust.Trust(new TrustedCertificate(certificate.Endpoint, certificate.Sha256));
                host.Log.Info($"Certificate of {certificate.Endpoint} trusted by the user (SHA-256 {certificate.Sha256}).");
            }
        }
    }

    public static Task WithCertificateTrustAsync(IWin32Window owner, AppHost host, Func<Task> action) =>
        WithCertificateTrustAsync(owner, host, async () =>
        {
            await action().ConfigureAwait(true);
            return true;
        });

    /// <summary>Kwadratowa miniatura (wycinek ze środka) w rozmiarze listy.</summary>
    public static Bitmap? LoadSquareThumbnail(string path, int size)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            var side = Math.Min(image.Width, image.Height);
            var source = new Rectangle((image.Width - side) / 2, (image.Height - side) / 2, side, side);
            var thumbnail = new Bitmap(size, size);
            using var graphics = Graphics.FromImage(thumbnail);
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, new Rectangle(0, 0, size, size), source, GraphicsUnit.Pixel);
            return thumbnail;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool AskTrust(IWin32Window owner, ServerCertificateInfo certificate, bool changed) =>
        MessageBox.Show(
            owner,
            ConnectionErrors.DescribeCertificate(certificate, changed),
            Strings.CertificateTitle,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
}

internal enum StatusKind
{
    Info,
    Success,
    Warning,
    Error,
}
