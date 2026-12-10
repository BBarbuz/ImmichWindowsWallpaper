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

    /// <param name="wait">Po restarcie (np. zmiana języka): ile czekać, aż poprzednia kopia się zamknie.</param>
    public static SingleInstance Acquire(TimeSpan wait = default)
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew && wait > TimeSpan.Zero)
        {
            try
            {
                createdNew = mutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                // Poprzednia kopia zakończyła się bez zwolnienia blokady: blokada jest teraz nasza.
                createdNew = true;
            }
        }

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
