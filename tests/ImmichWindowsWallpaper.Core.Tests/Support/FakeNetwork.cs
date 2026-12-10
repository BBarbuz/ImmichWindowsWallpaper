using System.Collections.Concurrent;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Network;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>Udawana sieć: bieżący odcisk i koszt połączenia.</summary>
public sealed class FakeNetworkInfo : INetworkInfo
{
    public static readonly NetworkFingerprint Home = new("Dom", "aa-bb-cc-00-00-01");
    public static readonly NetworkFingerprint Hotspot = new("Telefon", "aa-bb-cc-00-00-02");

    public NetworkSnapshot Current { get; set; } = new([Home]);

    public bool Metered { get; set; }

    public int Reads { get; private set; }

    public NetworkSnapshot GetCurrent()
    {
        Reads++;
        return Current;
    }

    public bool IsMetered() => Metered;
}

/// <summary>Udawany ping: każdy adres odpowiada, zawodzi albo milczy (aż do limitu czasu).</summary>
public sealed class FakePing
{
    private readonly ConcurrentDictionary<string, PingBehavior> _behavior = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> _calls = new();

    public enum PingBehavior
    {
        Answer,
        Fail,
        Hang,
    }

    public IReadOnlyList<string> Calls => [.. _calls];

    public PingBehavior this[string url]
    {
        get => _behavior.TryGetValue(url, out var b) ? b : PingBehavior.Fail;
        set => _behavior[url] = value;
    }

    public async Task PingAsync(Uri url, CancellationToken cancellationToken)
    {
        _calls.Enqueue(url.AbsoluteUri);
        switch (this[url.AbsoluteUri])
        {
            case PingBehavior.Answer:
                return;
            case PingBehavior.Hang:
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return;
            default:
                throw new ImmichException(ImmichErrorKind.Unreachable, $"Connection refused ({url.Host}).");
        }
    }

    /// <summary>Czeka (w czasie rzeczywistym), aż pingi wystartują; potem test przesuwa udawany zegar.</summary>
    public async Task WaitForCallsAsync(int count)
    {
        for (var i = 0; i < 500 && _calls.Count < count; i++)
        {
            await Task.Delay(10);
        }

        Assert.True(_calls.Count >= count, $"Expected {count} pings, got {_calls.Count}.");
    }
}
