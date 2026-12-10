using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

public sealed class ListLog : IAppLog
{
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    public void Write(LogLevel level, string message, Exception? exception = null)
    {
        lock (_gate)
        {
            _lines.Add($"{level}: {message}");
        }
    }
}
