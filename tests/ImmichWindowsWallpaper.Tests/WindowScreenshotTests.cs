using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Setup;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Ui;

namespace ImmichWindowsWallpaper.Tests;

/// <summary>
/// M4: zrzuty każdego okna i zakładki (jasny i ciemny motyw, 100% i 200%) do przejrzenia układu. W CI pliki PNG są
/// artefaktem „window-screenshots”. Test sprawdza też, że żadna kontrolka nie wychodzi poza okno.
/// Katalog: <c>IWW_SCREENSHOTS_DIR</c> albo <c>TestResults/screenshots</c>.
/// </summary>
[Collection(nameof(WindowsUiTests))]
public sealed class WindowScreenshotTests : IDisposable
{
    private static readonly ImmichAlbum[] SampleAlbums =
    [
        new("00000000-0000-4000-8000-000000000001", "Wakacje 2026 – Bałtyk", 248, false, null),
        new("00000000-0000-4000-8000-000000000002", "Rodzina", 1312, true, "Ania"),
        new("00000000-0000-4000-8000-000000000003", "Góry", 87, false, null),
        new("00000000-0000-4000-8000-000000000004", "Ogród", 15, true, "Tomek"),
    ];

    private readonly TestFiles _files = new();

    public void Dispose() => _files.Dispose();

    public static TheoryData<bool, int, string> Variants() => new()
    {
        { false, 100, "pl" },
        { true, 100, "pl" },
        { false, 150, "pl" },
        { false, 200, "pl" },
        { true, 200, "pl" },
        { false, 100, "en" },
    };

    [Theory]
    [MemberData(nameof(Variants))]
    public void M4_AllWindows_RenderWithinBounds(bool dark, int scale, string language)
    {
        var problems = new List<string>();
        var notes = new List<string>();
        StaThread.Run(() =>
        {
            var previousCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            Application.EnableVisualStyles();
            Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
            var host = CreateHost();
            try
            {
                var suffix = $"{language}-{(dark ? "dark" : "light")}-{scale}";

                using (var wizard = new WizardForm(host))
                {
                    foreach (var step in Enum.GetValues<SetupStep>())
                    {
                        wizard.ShowPreview(step, step == SetupStep.Albums ? SampleAlbums : null);
                        Capture(wizard, scale, $"wizard-{(int)step + 1}-{step}-{suffix}", problems, notes);
                    }
                }

                using (var settings = new SettingsForm(host, NoAppWindows.Instance))
                {
                    settings.ShowPreviewAlbums(SampleAlbums);
                    string[] tabs = ["connection", "albums", "display", "advanced"];
                    for (var i = 0; i < tabs.Length; i++)
                    {
                        settings.SelectTab(i);
                        Capture(settings, scale, $"settings-{i + 1}-{tabs[i]}-{suffix}", problems, notes);
                    }
                }

                using (var diagnostics = new DiagnosticsForm(host))
                {
                    Capture(diagnostics, scale, $"diagnostics-{suffix}", problems, notes);
                }

                using (var address = new AddressDialog(host.Settings.ServerAddresses[0]))
                {
                    Capture(address, scale, $"address-{suffix}", problems, notes);
                }
            }
            finally
            {
                host.DisposeAsync().AsTask().GetAwaiter().GetResult();
                Application.SetColorMode(SystemColorMode.Classic);
                CultureInfo.CurrentUICulture = previousCulture;
            }
        });

        foreach (var note in notes)
        {
            TestContext.Current.SendDiagnosticMessage(note);
        }

        var report = string.Join(Environment.NewLine, problems.Concat(notes));
        File.WriteAllText(Path.Combine(OutputDirectory(), $"layout-{(dark ? "dark" : "light")}-{scale}-{language}.txt"), report);
        Assert.True(problems.Count == 0, "Controls outside their window:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    private static string OutputDirectory()
    {
        var directory = Environment.GetEnvironmentVariable("IWW_SCREENSHOTS_DIR") is { Length: > 0 } configured
            ? configured
            : Path.Combine(AppContext.BaseDirectory, "TestResults", "screenshots");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void Capture(Form form, int scale, string name, List<string> problems, List<string> notes)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-32000, -32000);
        form.ShowInTaskbar = false;
        if (!form.Visible)
        {
            var designed = form.ClientSize;
            if (scale != 100)
            {
                // Tryb skalowania Font: większa czcionka okna = to samo, co wyższe DPI (200% ≈ 18 pt). Zmiana czcionki
                // skaluje tylko kontrolki w oknie, nie samo okno najwyższego poziomu; przy prawdziwym DPI Windows
                // powiększa też okno, więc tu robimy to ręcznie.
                form.Font = new Font(form.Font.FontFamily, form.Font.Size * scale / 100f);
                if (!form.AutoSize)
                {
                    form.ClientSize = new Size(designed.Width * scale / 100, designed.Height * scale / 100);
                }
            }

            form.Show();

            // Okno z AutoSize ma rozmiar swojej treści: jego oczekiwany rozmiar to rozmiar preferowany.
            form.Tag = form.AutoSize ? form.PreferredSize - (form.Size - form.ClientSize) : designed;
        }

        // Okno większe niż ekran maszyny testowej Windows przycina do ekranu; przy prawdziwym DPI ekran jest
        // odpowiednio większy. Wtedy zrzut powstaje, ale układu nie da się tu ocenić.
        var screen = Screen.FromControl(form).Bounds.Size;
        var expected = form.Tag is not Size design ? form.ClientSize
            : form.AutoSize ? design
            : new Size(design.Width * scale / 100, design.Height * scale / 100);
        var clipped = form.ClientSize.Width < expected.Width * 0.97 || form.ClientSize.Height < expected.Height * 0.97;

        // Okna wypełniają część danych asynchronicznie (np. raport diagnostyki): chwila na kontynuacje.
        var until = DateTime.UtcNow.AddMilliseconds(400);
        while (DateTime.UtcNow < until)
        {
            Application.DoEvents();
            Thread.Sleep(20);
        }

        form.PerformLayout();
        Application.DoEvents();
        if (clipped)
        {
            notes.Add($"{name}: not checked, the window ({expected.Width}×{expected.Height} at {scale}%) is larger than this machine's screen ({screen.Width}×{screen.Height}) and was clipped to {form.ClientSize.Width}×{form.ClientSize.Height}.");
        }
        else
        {
            CheckBounds(form, name, problems);
        }

        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        bitmap.Save(Path.Combine(OutputDirectory(), name + ".png"), ImageFormat.Png);
    }

    /// <summary>Widoczna kontrolka nie może wystawać poza obszar rodzica (obcięty tekst, ukryte przyciski).</summary>
    private static void CheckBounds(Control parent, string name, List<string> problems)
    {
        if (parent is ScrollableControl { AutoScroll: true })
        {
            return;
        }

        var client = parent.ClientRectangle;
        foreach (Control child in parent.Controls)
        {
            if (!child.Visible)
            {
                continue;
            }

            var bounds = child.Bounds;
            if (bounds.Right > client.Right + 1 || bounds.Bottom > client.Bottom + 1 || bounds.Left < -1 || bounds.Top < -1)
            {
                problems.Add($"{name}: {Describe(child)} {bounds} outside {Describe(parent)} {client}");
            }

            CheckBounds(child, name, problems);
        }
    }

    private static string Describe(Control control) =>
        $"{control.GetType().Name}{(string.IsNullOrEmpty(control.Text) ? string.Empty : " “" + control.Text[..Math.Min(30, control.Text.Length)] + "”")}";

    private AppHost CreateHost()
    {
        var paths = new AppPaths(_files.Path("data-" + Guid.NewGuid().ToString("N")));
        paths.EnsureCreated();
        var vault = new ApiKeyVault(new DpapiSecretProtector(), new SecretMasker());
        var settings = vault.WithApiKey(
            new AppSettings
            {
                ServerAddresses =
                [
                    new ServerAddress("Dom (LAN)", "http://192.168.1.10:2283/", [new NetworkFingerprint("Sieć domowa", "aa-bb-cc-dd-ee-ff")]),
                    new ServerAddress("Internet", "https://photos.example.org/"),
                ],
                AlbumIds = [SampleAlbums[0].Id],
                IncludeFavorites = true,
                ExcludedPhotoIds = ["00000000-0000-4000-8000-0000000000aa", "00000000-0000-4000-8000-0000000000bb"],
            },
            "screenshot-test-key");
        new SettingsStore(paths.SettingsFile, NullLog.Instance).Save(settings);
        return AppHost.Create(paths);
    }
}

/// <summary>Okna WinForms i globalny motyw aplikacji: testy jeden po drugim.</summary>
[CollectionDefinition(nameof(WindowsUiTests), DisableParallelization = true)]
public sealed class WindowsUiTests;
