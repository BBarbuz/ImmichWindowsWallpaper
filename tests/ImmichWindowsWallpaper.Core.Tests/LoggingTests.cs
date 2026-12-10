using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class LoggingTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData("x-api-key: SECRETVALUE123", "x-api-key: ***")]
    [InlineData("""{"apiKey":"SECRETVALUE123"}""", """{"apiKey":"***"}""")]
    [InlineData("""{"password": "hunter22"}""", """{"password": "***"}""")]
    [InlineData("Authorization: Bearer eyJhbGciOi.abc", "Authorization: Bearer ***")]
    [InlineData("GET /api/assets?token=abc123&size=preview", "GET /api/assets?token=***&size=preview")]
    [InlineData("accessToken=xyz789", "accessToken=***")]
    [InlineData("Nothing secret here: 42 photos", "Nothing secret here: 42 photos")]
    public void Secrets_AreMasked(string input, string expected)
    {
        Assert.Equal(expected, new SecretMasker().Apply(input));
    }

    [Fact]
    public void RegisteredSecret_IsMaskedAnywhere()
    {
        var masker = new SecretMasker();
        masker.Register("Zq8wPLM2kc0VuX");

        Assert.Equal("failed for *** at server", masker.Apply("failed for Zq8wPLM2kc0VuX at server"));
    }

    [Fact]
    public void FileLog_WritesMaskedLines_ToDailyFile()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
        var log = new FileLog(_dir.Path, time, new SecretMasker());

        log.Info("Connected with x-api-key: SECRETVALUE123");
        log.Error("Boom", new InvalidOperationException("details"));

        var file = Assert.Single(Directory.GetFiles(_dir.Path));
        var text = File.ReadAllText(file);
        Assert.Equal("log-20261210.txt", Path.GetFileName(file));
        Assert.Contains("INF Connected with x-api-key: ***", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRETVALUE123", text, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException: details", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FileLog_DeletesFilesOlderThanRetention()
    {
        var old = Path.Combine(_dir.Path, "log-20261201.txt");
        File.WriteAllText(old, "old");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-8));
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);

        new FileLog(_dir.Path, time, new SecretMasker()).Info("new");

        Assert.False(File.Exists(old));
    }

    [Fact]
    public void FileLog_KeepsTotalSizeUnderLimit()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var log = new FileLog(_dir.Path, time, new SecretMasker(), maxTotalBytes: 50_000);
        var line = new string('x', 500);

        for (var i = 0; i < 1_000; i++)
        {
            log.Info(line);
        }

        var total = Directory.GetFiles(_dir.Path).Sum(f => new FileInfo(f).Length);
        Assert.True(total <= 50_000, $"Total log size {total} B exceeds the limit.");
    }

    [Fact]
    public void FileLog_NeverThrows_WhenDirectoryIsUnusable()
    {
        var blocker = Path.Combine(_dir.Path, "file-not-dir");
        File.WriteAllText(blocker, "x");
        var log = new FileLog(Path.Combine(blocker, "logs"), TimeProvider.System, new SecretMasker());

        log.Error("still fine");
    }
}
