namespace ImmichWindowsWallpaper.Core.Logging;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>Minimalny interfejs logowania. Implementacje nigdy nie rzucają wyjątków.</summary>
public interface IAppLog
{
    void Write(LogLevel level, string message, Exception? exception = null);
}

public static class AppLogExtensions
{
    public static void Debug(this IAppLog log, string message) => log.Write(LogLevel.Debug, message);

    public static void Info(this IAppLog log, string message) => log.Write(LogLevel.Info, message);

    public static void Warn(this IAppLog log, string message, Exception? exception = null) => log.Write(LogLevel.Warning, message, exception);

    public static void Error(this IAppLog log, string message, Exception? exception = null) => log.Write(LogLevel.Error, message, exception);
}

public sealed class NullLog : IAppLog
{
    public static NullLog Instance { get; } = new();

    public void Write(LogLevel level, string message, Exception? exception = null)
    {
    }
}
