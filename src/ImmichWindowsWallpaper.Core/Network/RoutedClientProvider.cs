using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Core.Network;

/// <summary>
/// Dostarcza klienta Immich z kluczem dla adresu wybranego w bieżącej sieci (NET-4, NET-5, CON-8:
/// ten sam klucz dla wszystkich adresów jednego serwera).
/// </summary>
public sealed class RoutedClientProvider(ServerAddressRouter router, Func<Uri, ImmichClient> createClient) : IImmichClientProvider
{
    private readonly ServerAddressRouter _router = router ?? throw new ArgumentNullException(nameof(router));
    private readonly Func<Uri, ImmichClient> _createClient = createClient ?? throw new ArgumentNullException(nameof(createClient));

    public async Task<ImmichClient?> GetClientAsync(CancellationToken cancellationToken)
    {
        var address = await _router.GetActiveAsync(cancellationToken).ConfigureAwait(false);
        return address is null ? null : _createClient(address.Uri);
    }

    public void ReportUnreachable(ImmichClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (_router.Addresses.FirstOrDefault(a => a.Uri == client.ServerUrl) is { } address)
        {
            _router.ReportUnreachable(address);
        }
    }
}
