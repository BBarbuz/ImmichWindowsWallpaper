using System.Security.Principal;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper.Tests;

/// <summary>DIST-3: polecenia od drugiej kopii, instalatora i deinstalatora do działającej aplikacji.</summary>
public sealed class InstanceChannelTests
{
    [Fact]
    public async Task DIST3_Command_ReachesTheRunningCopy()
    {
        // Własna nazwa kanału: polecenie nie może trafić do aplikacji działającej na komputerze dewelopera.
        var pipe = "ImmichWindowsWallpaper-test-" + Guid.NewGuid().ToString("N");
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var channel = InstanceChannel.Listen(NullLog.Instance, c => received.TrySetResult(c), pipe);

        var sent = false;
        for (var attempt = 0; attempt < 20 && !sent; attempt++)
        {
            sent = InstanceChannel.Send(InstanceChannel.ExitCommand, TimeSpan.FromMilliseconds(500), pipe);
        }

        Assert.True(sent);
        Assert.Equal(InstanceChannel.ExitCommand, await received.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DIST3_PipeOfTheSameUser_IsTrusted_AlsoWhenElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();

        Assert.True(InstanceChannel.IsTrustedOwner(identity.User, identity));
        Assert.True(InstanceChannel.IsTrustedOwner(identity.Owner, identity));

        // Kopia uruchomiona jako administrator: właścicielem kanału jest grupa Administratorzy.
        Assert.True(InstanceChannel.IsTrustedOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), identity));
    }

    [Fact]
    public void DIST3_PipeOfAnotherUser_IsNotTrusted()
    {
        using var identity = WindowsIdentity.GetCurrent();

        Assert.False(InstanceChannel.IsTrustedOwner(new SecurityIdentifier("S-1-5-21-1111111111-2222222222-3333333333-1001"), identity));
        Assert.False(InstanceChannel.IsTrustedOwner(new SecurityIdentifier(WellKnownSidType.WorldSid, null), identity));
        Assert.False(InstanceChannel.IsTrustedOwner(null, identity));
    }
}
