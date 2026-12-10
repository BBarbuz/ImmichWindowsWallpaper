namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>Klient Immich dla adresu, który działa w bieżącej sieci (NET-4).</summary>
public interface IImmichClientProvider
{
    /// <summary>null: żaden adres serwera nie odpowiada.</summary>
    Task<ImmichClient?> GetClientAsync(CancellationToken cancellationToken);

    /// <summary>Adres klienta przestał odpowiadać; następne wywołanie wybierze adres od nowa.</summary>
    void ReportUnreachable(ImmichClient client);
}

/// <summary>Jeden stały adres (testy, okno połączenia).</summary>
public sealed class FixedClientProvider(ImmichClient client) : IImmichClientProvider
{
    private readonly ImmichClient _client = client ?? throw new ArgumentNullException(nameof(client));

    public Task<ImmichClient?> GetClientAsync(CancellationToken cancellationToken) => Task.FromResult<ImmichClient?>(_client);

    public void ReportUnreachable(ImmichClient client)
    {
    }
}
