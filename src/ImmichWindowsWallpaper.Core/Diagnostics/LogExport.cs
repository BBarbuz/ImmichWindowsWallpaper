using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;

namespace ImmichWindowsWallpaper.Core.Diagnostics;

/// <summary>
/// Eksport do zgłoszenia błędu: ZIP z logami, raportem diagnostyki i ustawieniami bez zaszyfrowanego klucza.
/// Wszystko przechodzi jeszcze raz przez maskowanie sekretów (NFR „Sekrety”).
/// </summary>
public static class LogExport
{
    public static void CreateZip(string logsDirectory, string report, AppSettings settings, SecretMasker masker, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(logsDirectory);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(masker);
        ArgumentException.ThrowIfNullOrEmpty(destinationPath);

        var temp = destinationPath + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                AddText(zip, "diagnostics.txt", masker.Apply(report));

                var safeSettings = settings with { ProtectedApiKey = null };
                AddText(zip, "settings.json", masker.Apply(JsonSerializer.Serialize(safeSettings, CoreJsonContext.Default.AppSettings)));

                if (Directory.Exists(logsDirectory))
                {
                    foreach (var log in Directory.GetFiles(logsDirectory, FileLog.FilePattern).Order(StringComparer.Ordinal))
                    {
                        // Bieżący plik logu jest otwarty do zapisu: czytamy go ze współdzieleniem.
                        string text;
                        using (var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8))
                        {
                            text = reader.ReadToEnd();
                        }

                        AddText(zip, "logs/" + Path.GetFileName(log), masker.Apply(text));
                    }
                }
            }

            File.Move(temp, destinationPath, overwrite: true);
        }
        finally
        {
            IO.AtomicFile.TryDelete(temp);
        }
    }

    /// <summary>Domyślna nazwa pliku, np. <c>ImmichWindowsWallpaper-logs-20261210-1530.zip</c>.</summary>
    public static string DefaultFileName(DateTimeOffset localNow) =>
        $"{AppInfo.ProductName}-logs-{localNow:yyyyMMdd-HHmm}.zip";

    private static void AddText(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(text);
    }
}
