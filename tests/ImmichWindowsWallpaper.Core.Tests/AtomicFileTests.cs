using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class AtomicFileTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void CACHE4_Write_ReplacesContent_AndLeavesNoTempFiles()
    {
        var path = _dir.Combine("state.json");
        AtomicFile.WriteAllBytes(path, "old"u8);

        AtomicFile.WriteAllBytes(path, "new"u8);

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public async Task CACHE4_FailedWrite_KeepsPreviousContent()
    {
        var path = _dir.Combine("state.json");
        AtomicFile.WriteAllBytes(path, "old"u8);

        await Assert.ThrowsAsync<InvalidOperationException>(() => AtomicFile.WriteAsync(
            path,
            async (stream, ct) =>
            {
                await stream.WriteAsync("partial"u8.ToArray(), ct);
                throw new InvalidOperationException("Crash in the middle of writing.");
            },
            TestContext.Current.CancellationToken));

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public void DeleteLeftovers_RemovesOnlyTempFiles()
    {
        File.WriteAllText(_dir.Combine("a.json"), "{}");
        File.WriteAllText(_dir.Combine("a.json.123.tmp"), "x");

        AtomicFile.DeleteLeftovers(_dir.Path);

        Assert.Equal(["a.json"], Directory.GetFiles(_dir.Path).Select(Path.GetFileName));
    }
}
