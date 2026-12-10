namespace ImmichWindowsWallpaper.Platform;

/// <summary>NFR „Jedna instancja”: druga kopia w tej samej sesji Windows nie startuje.</summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\ImmichWindowsWallpaper-3F1B6C2E-8D4A-4C7B-9E21-6A5D0F8B7C43";

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex, bool isFirst)
    {
        _mutex = mutex;
        IsFirst = isFirst;
    }

    public bool IsFirst { get; }

    public static SingleInstance Acquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        return new SingleInstance(mutex, createdNew);
    }

    public void Dispose()
    {
        if (IsFirst)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
    }
}
