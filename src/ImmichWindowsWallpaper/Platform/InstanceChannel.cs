using System.IO.Pipes;
using System.Text;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// Druga uruchomiona kopia prosi pierwszą (przez kanał nazwany dostępny tylko dla tego samego użytkownika)
/// o pokazanie okna ustawień i kończy działanie.
/// </summary>
internal sealed class InstanceChannel : IDisposable
{
    public const string ShowSettingsCommand = "show-settings";

    // Nazwa zawiera identyfikator sesji: każda sesja Windows ma własną kopię aplikacji.
    private static readonly string PipeName = $"ImmichWindowsWallpaper-{CurrentSessionId()}-3F1B6C2E";
    private readonly CancellationTokenSource _stop = new();
    private readonly IAppLog _log;

    private InstanceChannel(IAppLog log) => _log = log;

    /// <summary>Uruchamia nasłuch w pierwszej kopii; <paramref name="onCommand"/> jest wołane w wątku tła.</summary>
    public static InstanceChannel Listen(IAppLog log, Action<string> onCommand)
    {
        var channel = new InstanceChannel(log);
        _ = channel.ListenAsync(onCommand);
        return channel;
    }

    /// <summary>Wysyła polecenie do pierwszej kopii. false, gdy nie odpowiada.</summary>
    public static bool Send(string command, TimeSpan timeout)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((int)timeout.TotalMilliseconds);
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
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await using (server.ConfigureAwait(false))
                {
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var buffer = new byte[64];
                    var read = await server.ReadAsync(buffer, token).ConfigureAwait(false);
                    var command = Encoding.UTF8.GetString(buffer, 0, read).Trim();
                    if (command == ShowSettingsCommand)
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
