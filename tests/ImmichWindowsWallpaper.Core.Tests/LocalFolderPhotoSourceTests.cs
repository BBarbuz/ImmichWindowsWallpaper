using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class LocalFolderPhotoSourceTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task ListsJpegAndPng_Recursively_IgnoringOtherFiles()
    {
        Directory.CreateDirectory(_dir.Combine("sub"));
        File.WriteAllBytes(_dir.Combine("a.jpg"), TestImages.Jpeg());
        File.WriteAllBytes(_dir.Combine("b.JPEG"), TestImages.Jpeg());
        File.WriteAllBytes(_dir.Combine("sub", "c.png"), TestImages.Png());
        File.WriteAllText(_dir.Combine("notes.txt"), "x");
        File.WriteAllText(_dir.Combine("clip.mp4"), "x");

        var items = await new LocalFolderPhotoSource(_dir.Path).ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.Matches("^local-[0-9a-f]{32}$", i.Id));
    }

    [Fact]
    public async Task Ids_AreStable_AndChangeWhenFileChanges()
    {
        var path = _dir.Combine("a.jpg");
        File.WriteAllBytes(path, TestImages.Jpeg(1));
        var source = new LocalFolderPhotoSource(_dir.Path);
        var first = (await source.ListAsync(TestContext.Current.CancellationToken)).Single().Id;

        Assert.Equal(first, (await source.ListAsync(TestContext.Current.CancellationToken)).Single().Id);

        File.WriteAllBytes(path, TestImages.Jpeg(2, length: 300));
        Assert.NotEqual(first, (await source.ListAsync(TestContext.Current.CancellationToken)).Single().Id);
    }

    [Fact]
    public async Task MissingFolder_IsReportedAsUnavailable()
    {
        var source = new LocalFolderPhotoSource(_dir.Combine("missing"));

        await Assert.ThrowsAsync<PhotoSourceUnavailableException>(() => source.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Copy_RefusesPathsOutsideFolder()
    {
        var source = new LocalFolderPhotoSource(_dir.Combine("photos"));
        using var destination = new MemoryStream();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            source.CopyToAsync(new PhotoSourceItem("x", null, Path.Combine("..", "secret.jpg")), destination, TestContext.Current.CancellationToken));
    }
}
