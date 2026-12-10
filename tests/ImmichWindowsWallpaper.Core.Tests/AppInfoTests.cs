using ImmichWindowsWallpaper.Core;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class AppInfoTests
{
    [Fact]
    public void Version_IsSemVerWithoutBuildMetadata()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppInfo.Version));
        Assert.DoesNotContain("+", AppInfo.Version, StringComparison.Ordinal);
        Assert.Matches(@"^\d+\.\d+\.\d+", AppInfo.Version);
    }

    [Fact]
    public void CACHE1_DataDirectory_IsUnderGivenLocalAppData()
    {
        var localAppData = Path.Combine("C:", "Users", "test", "AppData", "Local");

        var dataDirectory = AppInfo.GetDataDirectory(localAppData);

        Assert.Equal(Path.Combine(localAppData, "ImmichWindowsWallpaper"), dataDirectory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CACHE1_DataDirectory_RejectsEmptyPath(string localAppData)
    {
        Assert.Throws<ArgumentException>(() => AppInfo.GetDataDirectory(localAppData));
    }
}
