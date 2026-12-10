namespace ImmichWindowsWallpaper.Core.State;

public enum PauseKind
{
    None,
    Until,
    Indefinite,
}

/// <summary>WP-8: stan pauzy, zapisany na dysku, więc przetrwa restart.</summary>
public sealed record PauseState(PauseKind Kind = PauseKind.None, DateTimeOffset? UntilUtc = null)
{
    public static PauseState None { get; } = new();

    public static PauseState Indefinite { get; } = new(PauseKind.Indefinite);

    public static PauseState For(DateTimeOffset nowUtc, TimeSpan duration) => new(PauseKind.Until, nowUtc.ToUniversalTime() + duration);

    /// <summary>„Do jutra”: do najbliższej północy czasu lokalnego, z uwzględnieniem zmian czasu letniego.</summary>
    public static PauseState UntilTomorrow(DateTimeOffset nowUtc, TimeZoneInfo localZone)
    {
        ArgumentNullException.ThrowIfNull(localZone);
        var localNow = TimeZoneInfo.ConvertTime(nowUtc, localZone);
        var midnight = localNow.Date.AddDays(1);

        // W kilku strefach zmiana czasu wypada o północy, więc ta godzina może nie istnieć.
        while (localZone.IsInvalidTime(midnight))
        {
            midnight = midnight.AddMinutes(30);
        }

        var offset = localZone.IsAmbiguousTime(midnight)
            ? localZone.GetAmbiguousTimeOffsets(midnight).Max()
            : localZone.GetUtcOffset(midnight);

        return new(PauseKind.Until, new DateTimeOffset(midnight, offset).ToUniversalTime());
    }

    public bool IsActive(DateTimeOffset nowUtc) => Kind switch
    {
        PauseKind.Indefinite => true,
        PauseKind.Until => UntilUtc is { } until && nowUtc < until,
        _ => false,
    };
}
