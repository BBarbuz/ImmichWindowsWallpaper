using System.Runtime.ExceptionServices;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// Uruchamia kod na osobnym wątku STA. Obiekty COM powłoki (np. IDesktopWallpaper) wymagają STA,
/// a silnik działa na wątkach puli (MTA).
/// </summary>
internal static class StaThread
{
    public static T Run<T>(Func<T> action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return action();
        }

        T result = default!;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
#pragma warning disable CA1031 // Wyjątek jest przekazywany do wątku wywołującego.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        })
        {
            IsBackground = true,
            Name = "IWW-STA",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }

    public static void Run(Action action) => Run<object?>(() =>
    {
        action();
        return null;
    });
}
