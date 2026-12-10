using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Core.Network;

/// <summary>Wynik sprawdzenia jednego adresu (do logu i okna diagnostyki, OFF-3).</summary>
public enum ProbeResult
{
    /// <summary>Odpowiedział na ping.</summary>
    Answered,

    /// <summary>Nie odpowiedział albo odpowiedział błędem.</summary>
    Failed,

    /// <summary>Brak odpowiedzi w limicie czasu.</summary>
    TimedOut,

    /// <summary>Niepotrzebny: wyżej na liście jest adres, który odpowiedział.</summary>
    Skipped,

    /// <summary>NET-2: warunek sieci nie pasuje do bieżącej sieci; adres nie był sprawdzany.</summary>
    OtherNetwork,
}

public sealed record AddressProbe(ServerAddress Address, ProbeResult Result, TimeSpan Elapsed, string? Error = null)
{
    /// <summary>Rodzaj błędu Immich, np. niezaufany certyfikat (do pytania w UI).</summary>
    public ImmichException? Exception { get; init; }
}

/// <summary>Wynik wyboru adresu: zwycięzca (albo null = offline) i wyniki wszystkich adresów.</summary>
public sealed record AddressSelection(
    ServerAddress? Selected,
    IReadOnlyList<AddressProbe> Probes,
    NetworkSnapshot Network,
    DateTimeOffset CheckedUtc,
    string Reason);

/// <summary>
/// NET-4: równoległy <c>GET /api/server/ping</c> (bez klucza) do adresów pasujących do bieżącej sieci, limit 3 s.
/// Wygrywa najwyższy w kolejności, który odpowiedział. Wynik jest znany, gdy tylko odpowie adres, nad którym
/// wszystkie wyższe już zawiodły, więc w domu nie trzeba czekać na limit czasu adresów z Internetu.
/// NET-6: adres Tailscale przy wyłączonym VPN po prostu nie odpowiada.
/// </summary>
public static class AddressSelector
{
    public static TimeSpan PingTimeout => ImmichClient.PingTimeout;

    public static async Task<AddressSelection> SelectAsync(
        IReadOnlyList<ServerAddress> addresses,
        NetworkSnapshot network,
        Func<Uri, CancellationToken, Task> ping,
        TimeProvider time,
        string reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(ping);
        ArgumentNullException.ThrowIfNull(time);

        var probes = new AddressProbe?[addresses.Count];
        var candidates = new List<int>();
        for (var i = 0; i < addresses.Count; i++)
        {
            if (addresses[i].AppliesTo(network))
            {
                candidates.Add(i);
            }
            else
            {
                probes[i] = new AddressProbe(addresses[i], ProbeResult.OtherNetwork, TimeSpan.Zero);
            }
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var tasks = candidates.ToDictionary(i => i, i => ProbeAsync(addresses[i], ping, time, stop.Token));
        var pending = new HashSet<Task<AddressProbe>>(tasks.Values);
        int? winner = null;
        try
        {
            while (pending.Count > 0)
            {
                var done = await Task.WhenAny(pending).ConfigureAwait(false);
                pending.Remove(done);
                cancellationToken.ThrowIfCancellationRequested();

                // Zwycięzca jest pewny, gdy odpowiedział, a wszystkie wyższe adresy już zawiodły.
                winner = null;
                foreach (var i in candidates)
                {
                    var task = tasks[i];
                    if (!task.IsCompleted)
                    {
                        break;
                    }

                    if (task.Result.Result == ProbeResult.Answered)
                    {
                        winner = i;
                        break;
                    }
                }

                if (winner is not null)
                {
                    break;
                }
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(tasks.Values).ConfigureAwait(false);
        }

        foreach (var (i, task) in tasks)
        {
            var probe = task.Result;
            probes[i] = winner is { } w && i > w && probe.Result != ProbeResult.Answered
                ? probe with { Result = ProbeResult.Skipped, Error = null, Exception = null }
                : probe;
        }

        return new AddressSelection(
            winner is { } index ? addresses[index] : null,
            [.. probes.Select(p => p!)],
            network,
            time.GetUtcNow(),
            reason);
    }

    private static async Task<AddressProbe> ProbeAsync(ServerAddress address, Func<Uri, CancellationToken, Task> ping, TimeProvider time, CancellationToken stop)
    {
        var start = time.GetTimestamp();
        using var timeout = new CancellationTokenSource(PingTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, timeout.Token);
        try
        {
            await Task.Yield();
            await ping(address.Uri, linked.Token).ConfigureAwait(false);
            return new AddressProbe(address, ProbeResult.Answered, time.GetElapsedTime(start));
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !stop.IsCancellationRequested)
        {
            return new AddressProbe(address, ProbeResult.TimedOut, time.GetElapsedTime(start), "no answer within 3 s");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return new AddressProbe(address, ProbeResult.Skipped, time.GetElapsedTime(start));
        }
        catch (ImmichException ex) when (ex.Kind == ImmichErrorKind.Unreachable && timeout.IsCancellationRequested)
        {
            return new AddressProbe(address, ProbeResult.TimedOut, time.GetElapsedTime(start), ex.Message);
        }
        catch (ImmichException ex)
        {
            return new AddressProbe(address, ProbeResult.Failed, time.GetElapsedTime(start), ex.Message) { Exception = ex };
        }
#pragma warning disable CA1031 // Każdy inny błąd adresu oznacza tylko, że ten adres odpada.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return new AddressProbe(address, ProbeResult.Failed, time.GetElapsedTime(start), ex.Message);
        }
    }

    /// <summary>Krótki opis do logu, bez kluczy (ping idzie bez klucza).</summary>
    public static string Describe(AddressSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var parts = selection.Probes.Select(p => $"{p.Address.Name}: {p.Result}{(p.Error is null ? string.Empty : " (" + p.Error + ")")}");
        return $"{(selection.Selected is { } s ? "using " + s.Name : "no address answers")} [{string.Join("; ", parts)}]";
    }
}
