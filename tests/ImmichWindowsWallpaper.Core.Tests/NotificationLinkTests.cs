using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M5, OFF-4: adresy przycisków powiadomień i ich ochrona tokenem.</summary>
public sealed class NotificationLinkTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData(NotificationAction.Dismiss, "offline")]
    [InlineData(NotificationAction.Install, "update:0.2.0")]
    [InlineData(NotificationAction.Albums, "albums:a,b")]
    [InlineData(NotificationAction.Diagnostics, null)]
    public void OFF4_RoundTrip(NotificationAction action, string? key)
    {
        var link = NotificationLinks.Build(action, key, Token);

        Assert.StartsWith("immich-wallpaper:", link, StringComparison.Ordinal);
        Assert.True(NotificationLinks.TryParse(link, Token, out var parsed, out var parsedKey));
        Assert.Equal(action, parsed);
        Assert.Equal(key, parsedKey);
    }

    [Theory]
    [InlineData("immich-wallpaper:install")]
    [InlineData("immich-wallpaper:install?t=wrong")]
    [InlineData("immich-wallpaper:dismiss?key=offline&t=")]
    public void OFF4_WithoutValidToken_OnlyOpensDiagnostics(string link)
    {
        Assert.True(NotificationLinks.TryParse(link, Token, out var action, out var key));

        Assert.Equal(NotificationAction.Diagnostics, action);
        Assert.Null(key);
    }

    [Theory]
    [InlineData("immich-wallpaper:explode?t=" + Token)]
    [InlineData("immich-wallpaper:42?t=" + Token)]
    public void OFF4_UnknownAction_OpensDiagnostics(string link)
    {
        Assert.True(NotificationLinks.TryParse(link, Token, out var action, out _));
        Assert.Equal(NotificationAction.Diagnostics, action);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.org/")]
    [InlineData("--restart")]
    public void OFF4_NotALink(string? link) => Assert.False(NotificationLinks.TryParse(link, Token, out _, out _));

    [Fact]
    public void OFF4_Token_IsCreatedOnce_AndSurvivesRestart()
    {
        using var dir = new TempDirectory();
        var time = new FakeTimeProvider();
        var path = dir.Combine("alerts.json");

        var first = new AlertCenter(path, time, new ListLog()).ActivationToken;
        var again = new AlertCenter(path, time, new ListLog()).ActivationToken;

        Assert.Equal(32, first.Length);
        Assert.Equal(first, again);
    }
}
