namespace ImmichWindowsWallpaper.Ui;

/// <summary>Otwieranie okien aplikacji (jedno okno każdego rodzaju) i restart; implementuje je ikona w zasobniku.</summary>
internal interface IAppWindows
{
    void ShowWizard();

    void ShowSettings();

    void ShowDiagnostics();

    /// <summary>Uruchamia aplikację ponownie (np. po zmianie języka).</summary>
    void Restart();
}

/// <summary>Brak akcji: testy okien.</summary>
internal sealed class NoAppWindows : IAppWindows
{
    public static NoAppWindows Instance { get; } = new();

    public void ShowWizard()
    {
    }

    public void ShowSettings()
    {
    }

    public void ShowDiagnostics()
    {
    }

    public void Restart()
    {
    }
}
