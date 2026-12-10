namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>WP-5: tryb dopasowania zdjęcia do ekranu.</summary>
public enum WallpaperFit
{
    /// <summary>Wypełnij (domyślnie): kadruje zdjęcie, żeby pokryło cały ekran.</summary>
    Fill,

    /// <summary>Dopasuj: całe zdjęcie widoczne, puste pasy w kolorze tła.</summary>
    Fit,

    /// <summary>Rozciągnij: zniekształca proporcje.</summary>
    Stretch,

    /// <summary>Wyśrodkuj: bez skalowania.</summary>
    Center,

    /// <summary>Rozciągnij na wszystkie monitory (WP-6).</summary>
    Span,
}
