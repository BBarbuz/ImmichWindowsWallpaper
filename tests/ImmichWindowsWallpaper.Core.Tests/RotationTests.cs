using ImmichWindowsWallpaper.Core.Rotation;
using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class RotationTests
{
    private static HashSet<string> Ids(int count) => [.. Enumerable.Range(1, count).Select(i => $"p{i:D2}")];

    [Fact]
    public void WP4_ShowsEveryPhotoOnceBeforeRepeating()
    {
        var state = new RotationState();
        var available = Ids(20);
        var random = new Random(1);

        var firstCycle = Enumerable.Range(0, 20).Select(_ => RotationPlanner.Next(state, available, null, random)!).ToList();

        Assert.Equal(available.Order(), firstCycle.Order());

        // 21. zdjęcie zaczyna nowy cykl.
        Assert.NotNull(RotationPlanner.Next(state, available, firstCycle[^1], random));
        Assert.Equal(1, state.CycleNumber);
        Assert.Equal(1, state.Position);
    }

    [Fact]
    public void WP4_NewCycle_DoesNotStartWithCurrentWallpaper()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var state = new RotationState();
            var available = Ids(3);
            var random = new Random(seed);
            string? current = null;
            for (var i = 0; i < 3; i++)
            {
                current = RotationPlanner.Next(state, available, current, random);
            }

            var next = RotationPlanner.Next(state, available, current, random);

            Assert.NotEqual(current, next);
        }
    }

    [Fact]
    public void WP4_StateSurvivesRestart_NoRepeatsAcrossIt()
    {
        var available = Ids(10);
        var state = new RotationState();
        var shown = Enumerable.Range(0, 4).Select(_ => RotationPlanner.Next(state, available, null, new Random(5))!).ToList();

        // „Restart”: ten sam zapisany stan, inny generator losowy.
        var restored = new RotationState { Order = [.. state.Order], Position = state.Position, CycleNumber = state.CycleNumber };
        shown.AddRange(Enumerable.Range(0, 6).Select(_ => RotationPlanner.Next(restored, available, null, new Random(99))!));

        Assert.Equal(10, shown.Distinct().Count());
    }

    [Fact]
    public void WP4_NewPhotosMidCycle_AreShownInThisCycle_AndRemovedOnesDisappear()
    {
        var state = new RotationState();
        var available = Ids(5);
        var random = new Random(3);
        var shown = new List<string> { RotationPlanner.Next(state, available, null, random)!, RotationPlanner.Next(state, available, null, random)! };

        var notYetShown = available.Except(shown).First();
        available.Remove(notYetShown);
        available.Add("new1");
        available.Add("new2");

        while (state.Position < state.Order.Count)
        {
            shown.Add(RotationPlanner.Next(state, available, null, random)!);
        }

        Assert.DoesNotContain(notYetShown, shown);
        Assert.Contains("new1", shown);
        Assert.Contains("new2", shown);
        Assert.Equal(shown.Count, shown.Distinct().Count());
    }

    [Fact]
    public void WP4_RemovingAlreadyShownPhoto_KeepsPositionConsistent()
    {
        var state = new RotationState { Order = ["a", "b", "c", "d"], Position = 2 };

        RotationPlanner.Reconcile(state, new HashSet<string> { "b", "c", "d" }, new Random(0));

        Assert.Equal(["b", "c", "d"], state.Order);
        Assert.Equal(1, state.Position);
        Assert.Equal(["c", "d"], RotationPlanner.Unshown(state).Order());
    }

    [Fact]
    public void WP4_EmptyCache_ReturnsNoPhoto()
    {
        Assert.Null(RotationPlanner.Next(new RotationState(), new HashSet<string>(), null, new Random(0)));
    }

    [Fact]
    public void WP4_CorruptedPosition_IsClamped()
    {
        var state = new RotationState { Order = ["a", "b"], Position = 50 };

        var next = RotationPlanner.Next(state, new HashSet<string> { "a", "b" }, "b", new Random(0));

        Assert.NotNull(next);
        Assert.Equal(1, state.Position);
    }
}
