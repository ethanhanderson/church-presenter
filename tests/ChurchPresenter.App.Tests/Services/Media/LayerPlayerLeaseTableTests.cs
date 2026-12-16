using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class LayerPlayerLeaseTableTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void I159_one_player_per_layer_no_matter_how_many_screens_show_it(int screenCount)
    {
        var table = new LayerPlayerLeaseTable<object>();
        int created = 0;
        object[] players = Enumerable.Range(0, screenCount)
            .Select(i => table.Acquire(LayerSlotId.For($"screen-{i}", OutputLayerKind.Media), 1, _ => { created++; return new object(); }))
            .ToArray();

        Assert.AreEqual(1, created);
        Assert.AreEqual(1, table.PlayerCount);
        Assert.AreEqual(screenCount, table.HolderCount(LayerSlotId.For("screen-0", OutputLayerKind.Media), 1));
        Assert.IsTrue(players.All(p => ReferenceEquals(p, players[0])));
    }

    [TestMethod]
    public void I159_players_grow_with_layers_not_screens()
    {
        var table = new LayerPlayerLeaseTable<object>();
        foreach (string screen in new[] { "a", "b", "c" })
        {
            table.Acquire(LayerSlotId.For(screen, OutputLayerKind.Media), 1, _ => new object());
            table.Acquire(LayerSlotId.For(screen, OutputLayerKind.LiveVideo), 1, _ => new object());
        }

        Assert.AreEqual(2, table.PlayerCount);
    }

    [TestMethod]
    public void I159_player_is_handed_back_for_disposal_only_when_the_last_screen_releases_it()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Media);
        LayerSlotId b = LayerSlotId.For("b", OutputLayerKind.Media);
        object player = table.Acquire(a, 1, _ => new object());
        table.Acquire(b, 1, _ => new object());

        Assert.IsNull(table.Release(a, 1));
        Assert.AreSame(player, table.TryGet(b, 1));
        Assert.AreSame(player, table.Release(b, 1));
        Assert.AreEqual(0, table.PlayerCount);
    }

    [TestMethod]
    public void I159_adopting_a_prepared_player_keeps_the_screens_already_holding_the_layer()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Media);
        object prepared = new();
        table.Acquire(a, 1, _ => new object());

        table.Adopt(LayerSlotId.For("b", OutputLayerKind.Media), 1, prepared);

        Assert.AreEqual(1, table.PlayerCount);
        Assert.AreEqual(2, table.HolderCount(a, 1));
        Assert.AreSame(prepared, table.TryGet(a, 1));
    }

    [TestMethod]
    public void I159_a_custom_media_layer_and_the_built_in_media_layer_get_two_players_on_one_screen()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId builtIn = LayerSlotId.For("main", new LayerId(BuiltInLayerIds.Media));
        LayerSlotId custom = LayerSlotId.For("main", new LayerId("custom-b-roll"));

        object first = table.Acquire(builtIn, 1, _ => new object());
        object second = table.Acquire(custom, 1, _ => new object());

        Assert.AreNotSame(first, second);
        Assert.AreEqual(2, table.PlayerCount);
        Assert.AreNotEqual(builtIn, custom);
        Assert.AreSame(second, table.Release(custom, 1));
        Assert.AreSame(first, table.TryGet(builtIn, 1));
    }

    [TestMethod]
    public void I159_one_custom_media_layer_on_three_screens_shares_one_player()
    {
        var table = new LayerPlayerLeaseTable<object>();
        var layer = new LayerId("custom-b-roll");
        object[] players = new[] { "a", "b", "c" }.Select(screen => table.Acquire(LayerSlotId.For(screen, layer), 1, _ => new object())).ToArray();

        Assert.AreEqual(1, table.PlayerCount);
        Assert.IsTrue(players.All(p => ReferenceEquals(p, players[0])));
    }

    [TestMethod]
    public void I159_adopting_a_different_player_returns_the_replaced_one_so_the_caller_can_dispose_it()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Media);
        object original = table.Acquire(a, 1, _ => new object());
        object prepared = new();

        object? replaced = table.Adopt(LayerSlotId.For("b", OutputLayerKind.Media), 1, prepared);

        Assert.AreSame(original, replaced);
        Assert.AreSame(prepared, table.TryGet(a, 1));
        Assert.IsNull(table.Adopt(LayerSlotId.For("c", OutputLayerKind.Media), 1, prepared), "adopting the same player replaces nothing");
    }

    [TestMethod]
    public void I159_a_new_take_on_one_layer_gets_a_new_player_and_the_old_take_keeps_its_own()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId main = LayerSlotId.For("main", new LayerId("custom-b-roll"));
        LayerSlotId side = LayerSlotId.For("side", new LayerId("custom-b-roll"));

        object first = table.Acquire(main, 1, _ => new object());
        object sameTakeOtherScreen = table.Acquire(side, 1, _ => new object());
        object second = table.Acquire(main, 2, _ => new object());

        Assert.AreSame(first, sameTakeOtherScreen, "two screens of one take share one player (I159)");
        Assert.AreNotSame(first, second, "a retake of the same layer gets a new player");
        Assert.AreEqual(2, table.PlayerCount);
        Assert.AreSame(first, table.TryGet(main, 1));
        Assert.AreSame(second, table.TryGet(main, 2));
        Assert.AreEqual(2, table.HolderCount(main, 1));
        Assert.AreEqual(1, table.HolderCount(main, 2));
    }

    [TestMethod]
    public void I159_releasing_before_a_take_hands_back_only_the_older_players_this_screen_was_last_to_hold()
    {
        var table = new LayerPlayerLeaseTable<object>();
        var layer = new LayerId("custom-b-roll");
        LayerSlotId main = LayerSlotId.For("main", layer);
        LayerSlotId side = LayerSlotId.For("side", layer);
        object take1 = table.Acquire(main, 1, _ => new object());
        object take2 = table.Acquire(main, 2, _ => new object());
        table.Acquire(side, 2, _ => new object());
        object take3 = table.Acquire(main, 3, _ => new object());
        object otherLayer = table.Acquire(LayerSlotId.For("main", new LayerId("custom-other")), 1, _ => new object());

        IReadOnlyList<object> released = table.ReleaseBefore(main, 3);

        CollectionAssert.AreEquivalent(new[] { take1 }, released.ToArray(), "take 2 is still held by the side screen; take 3 is the one to keep");
        Assert.AreSame(take2, table.TryGet(side, 2));
        Assert.AreSame(take3, table.TryGet(main, 3));
        Assert.AreSame(otherLayer, table.TryGet(LayerSlotId.For("main", new LayerId("custom-other")), 1), "another layer is not touched");
        Assert.HasCount(2, table.ReleaseBefore(side, long.MaxValue).Concat(table.ReleaseBefore(main, long.MaxValue)).ToArray(), "take 2 goes with its last holder, then take 3");
    }

    [TestMethod]
    public void I159_a_prepared_player_adopted_for_a_take_does_not_replace_the_player_of_another_take()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Media);
        object old = table.Acquire(a, 1, _ => new object());
        object prepared = new();

        object? replaced = table.Adopt(a, 2, prepared);

        Assert.IsNull(replaced);
        Assert.AreSame(old, table.TryGet(a, 1));
        Assert.AreSame(prepared, table.TryGet(a, 2));
    }
    [TestMethod]
    public void LeaseCounter_never_goes_negative_and_reports_the_last_release()
    {
        var counter = new LeaseCounter();
        counter.Acquire();
        counter.Acquire();

        Assert.IsTrue(counter.TryRelease(out bool last));
        Assert.IsFalse(last);
        Assert.IsTrue(counter.TryRelease(out last));
        Assert.IsTrue(last);
        Assert.IsFalse(counter.TryRelease(out last), "an extra release is ignored");
        Assert.IsFalse(last);
        Assert.AreEqual(0, counter.Count);
    }

    [TestMethod]
    public async Task DisposalBatch_disposes_every_item_then_throws_one_aggregate()
    {
        var disposed = new List<string>();
        var batch = new DisposalBatch();

        await batch.DisposeAsync(new FakeDisposable("a", disposed, fail: true));
        await batch.DisposeAsync(new FakeDisposable("b", disposed, fail: false));
        batch.Dispose(new FakeDisposable("c", disposed, fail: true));

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, disposed);
        AggregateException error = Assert.ThrowsExactly<AggregateException>(batch.ThrowIfAny);
        Assert.HasCount(2, error.InnerExceptions);
    }

    [TestMethod]
    public void DisposalBatch_throws_nothing_when_every_disposal_succeeds()
    {
        var batch = new DisposalBatch();
        batch.Dispose(new FakeDisposable("a", [], fail: false));
        batch.ThrowIfAny();
    }

    private sealed class FakeDisposable(string name, List<string> log, bool fail) : IAsyncDisposable, IDisposable
    {
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
            log.Add(name);
            if (fail)
                throw new InvalidOperationException(name);
        }
    }}

[TestClass]
public sealed class LayerPlayerLeaseTableInSlideTests
{
    [TestMethod]
    public void I159_in_slide_players_are_one_per_layer_take_and_element_for_any_screen_count()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Slide);
        LayerSlotId b = LayerSlotId.For("b", OutputLayerKind.Slide);
        int created = 0;
        object first = table.Acquire(a, 5, _ => { created++; return new object(); }, "bg");
        object second = table.Acquire(b, 5, _ => { created++; return new object(); }, "bg");
        object otherElement = table.Acquire(a, 5, _ => { created++; return new object(); }, "node-2");

        Assert.AreSame(first, second);
        Assert.AreNotSame(first, otherElement);
        Assert.AreEqual(2, created);
        Assert.AreEqual(2, table.HolderCount(a, 5, "bg"));
    }

    [TestMethod]
    public void I159_a_newer_take_releases_the_older_in_slide_players_only_for_the_last_screen()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Slide);
        LayerSlotId b = LayerSlotId.For("b", OutputLayerKind.Slide);
        table.Acquire(a, 1, _ => new object(), "bg");
        table.Acquire(b, 1, _ => new object(), "bg");
        table.Acquire(a, 2, _ => new object(), "bg");

        Assert.AreEqual(0, table.ReleaseBefore(a, 2).Count, "screen b still shows take 1");
        Assert.AreEqual(1, table.ReleaseBefore(b, 2).Count);
        Assert.IsNotNull(table.TryGet(a, 2, "bg"));
    }

    [TestMethod]
    public void I159_a_screen_that_leaves_the_topology_gives_back_the_players_only_it_held()
    {
        var table = new LayerPlayerLeaseTable<object>();
        LayerSlotId a = LayerSlotId.For("a", OutputLayerKind.Slide);
        LayerSlotId b = LayerSlotId.For("b", OutputLayerKind.Slide);
        object shared = table.Acquire(a, 1, _ => new object(), "bg");
        table.Acquire(b, 1, _ => new object(), "bg");
        object onlyA = table.Acquire(a, 2, _ => new object(), "bg");

        IReadOnlyList<object> released = table.ReleaseScreen("a");

        Assert.AreSame(onlyA, Assert.ContainsSingle(released));
        Assert.AreSame(shared, table.TryGet(b, 1, "bg"));
    }
}
