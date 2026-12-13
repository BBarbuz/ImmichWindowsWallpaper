using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// Druga uruchomiona kopia prosi pierwszą (przez kanał nazwany dostępny tylko dla tego samego użytkownika)
/// o pokazanie okna ustawień albo przekazuje jej adres z przycisku powiadomienia (OFF-4) i kończy działanie.
/// </summary>
internal sealed class InstanceChannel : IDisposable
{
    public const string ShowSettingsCommand = "show-settings";

    /// <summary>DIST-3, DIST-4: instalator i deinstalator proszą działającą kopię o zamknięcie.</summary>
    public const string ExitCommand = "exit";

    /// <summary>Przedrostek polecenia z adresem <c>immich-wallpaper:</c> (przycisk powiadomienia).</summary>
    public const string LinkCommandPrefix = "link ";

    private const int MaxCommandBytes = 4096;

    // Nazwa zawiera identyfikator sesji: każda sesja Windows ma własną kopię aplikacji.
    private static readonly string PipeName = $"ImmichWindowsWallpaper-{CurrentSessionId()}-3F1B6C2E";
    private readonly CancellationTokenSource _stop = new();
    private readonly IAppLog _log;
    private readonly string _pipeName;

    private InstanceChannel(IAppLog log, string pipeName)
    {
        _log = log;
        _pipeName = pipeName;
    }

    /// <summary>Uruchamia nasłuch w pierwszej kopii; <paramref name="onCommand"/> jest wołane w wątku tła.</summary>
    public static InstanceChannel Listen(IAppLog log, Action<string> onCommand) => Listen(log, onCommand, PipeName);

    /// <summary>Wysyła polecenie do pierwszej kopii. false, gdy nie odpowiada.</summary>
    public static bool Send(string command, TimeSpan timeout) => Send(command, timeout, PipeName);

    /// <summary>Z inną nazwą kanału: testy nie mogą trafić do działającej aplikacji.</summary>
    internal static InstanceChannel Listen(IAppLog log, Action<string> onCommand, string pipeName)
    {
        var channel = new InstanceChannel(log, pipeName);
        _ = channel.ListenAsync(onCommand);
        return channel;
    }

    internal static bool Send(string command, TimeSpan timeout, string pipeName)
    {
        try
        {
            // Bez PipeOptions.CurrentUserOnly: .NET porównuje wtedy właściciela kanału z domyślnym właścicielem tokenu,
            // którym w procesie z uprawnieniami administratora jest grupa Administratorzy, a nie użytkownik. Instalator
            // uruchomiony jako administrator nie mógł więc poprosić zwykłej kopii o zamknięcie (DIST-3, 0.1.0).
            using var client = new NamedPipeClientStream(
                ".",
                pipeName,
                PipeAccessRights.Write | PipeAccessRights.ReadPermissions,
                PipeOptions.None,
                TokenImpersonationLevel.None,
                HandleInheritability.None);
            client.Connect((int)timeout.TotalMilliseconds);

            // Kanał innego użytkownika o tej samej nazwie nie dostanie polecenia.
            using (var identity = WindowsIdentity.GetCurrent())
            {
                if (!IsTrustedOwner(client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier, identity))
                {
                    return false;
                }
            }

            var bytes = Encoding.UTF8.GetBytes(command);
            client.Write(bytes);
            client.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Kanał utworzyła kopia tego samego użytkownika: właścicielem jest użytkownik albo, gdy kopia działa z uprawnieniami
    /// administratora, grupa Administratorzy (taki kanał może utworzyć tylko proces z pełnymi uprawnieniami).
    /// </summary>
    internal static bool IsTrustedOwner(SecurityIdentifier? owner, WindowsIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return owner is not null
            && (owner == identity.User || owner == identity.Owner || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
    }

    private static int CurrentSessionId()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return process.SessionId;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    private async Task ListenAsync(Action<string> onCommand)
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await using (server.ConfigureAwait(false))
                {
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var buffer = new byte[MaxCommandBytes];
                    var total = 0;
                    int read;
                    while (total < buffer.Length && (read = await server.ReadAsync(buffer.AsMemory(total), token).ConfigureAwait(false)) > 0)
                    {
                        total += read;
                    }

                    var command = Encoding.UTF8.GetString(buffer, 0, total).Trim();
                    if (command is ShowSettingsCommand or ExitCommand || command.StartsWith(LinkCommandPrefix, StringComparison.Ordinal))
                    {
                        onCommand(command);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (IOException ex)
            {
                _log.Warn($"Instance channel error: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
