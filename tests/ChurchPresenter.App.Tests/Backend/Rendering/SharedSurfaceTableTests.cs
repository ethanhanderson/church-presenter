using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Rendering;

/// <summary>Reference counting and spare policy of the shared static surfaces (I159, C738).</summary>
[TestClass]
public sealed class SharedSurfaceTableTests
{
    private static SharedRasterKey Key(string layer = "slide", long take = 1, string content = "a", string variant = "scene", int w = 1920, int h = 1080, int generation = 0) =>
        new(new LayerId(layer), take, content, variant, w, h, generation);

    private static object Create(int w, int h) => new object();

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void I159_screens_of_one_key_share_one_surface_and_only_the_first_draws(int screens)
    {
        var table = new SharedSurfaceTable<object>();
        int created = 0;
        List<SurfaceLease<object>> leases = [];
        for (int i = 0; i < screens; i++)
        {
            SurfaceLease<object> lease = table.Acquire(Key(), (w, h) => { created++; return new object(); });
            Assert.AreEqual(i == 0, lease.NeedsDraw);
            if (i == 0)
                table.MarkDrawn(lease);
            leases.Add(lease);
        }

        Assert.AreEqual(1, created);
        Assert.AreEqual(1, table.InUseCount);
        Assert.AreEqual(screens, table.HolderCount(Key()));
        Assert.IsTrue(leases.All(l => ReferenceEquals(l.Surface, leases[0].Surface)));
    }

    [TestMethod]
    public void I159_a_surface_leaves_use_only_when_the_last_holder_releases_it()
    {
        var table = new SharedSurfaceTable<object>(maxSpares: 0);
        SurfaceLease<object> a = table.Acquire(Key(), Create);
        SurfaceLease<object> b = table.Acquire(Key(), Create);

        Assert.IsTrue(table.Release(a));
        Assert.AreEqual(0, table.RetiredCount, "another screen still shows the surface");
        Assert.AreEqual(1, table.InUseCount);

        Assert.IsTrue(table.Release(b));
        Assert.AreEqual(0, table.InUseCount);
        Assert.AreSame(a.Surface, Assert.ContainsSingle(table.DrainRetired()));
    }

    [TestMethod]
    public void I159_a_release_is_counted_once_per_lease()
    {
        var table = new SharedSurfaceTable<object>(maxSpares: 0);
        SurfaceLease<object> a = table.Acquire(Key(), Create);
        SurfaceLease<object> b = table.Acquire(Key(), Create);

        Assert.IsTrue(table.Release(a));
        Assert.IsFalse(table.Release(a), "a second release of the same lease changes nothing");
        Assert.AreEqual(1, table.HolderCount(Key()));
        Assert.IsTrue(table.Release(b));
    }

    [TestMethod]
    public void I159_different_take_content_size_or_variant_get_different_surfaces()
    {
        var table = new SharedSurfaceTable<object>();
        SharedRasterKey[] keys =
        [
            Key(), Key(take: 2), Key(content: "b"), Key(variant: "run:0"), Key(w: 1280, h: 720), Key(layer: "custom"),
        ];
        object[] surfaces = keys.Select(k => table.Acquire(k, Create).Surface).ToArray();

        Assert.AreEqual(keys.Length, surfaces.Distinct().Count());
    }

    [TestMethod]
    public void C738_a_released_surface_becomes_a_spare_and_the_next_key_of_that_size_reuses_it()
    {
        var table = new SharedSurfaceTable<object>();
        SurfaceLease<object> old = table.Acquire(Key(take: 1), Create);
        table.MarkDrawn(old);
        table.Release(old);
        Assert.AreEqual(1, table.SpareCount);

        SurfaceLease<object> next = table.Acquire(Key(take: 2), (w, h) => throw new AssertFailedException("a spare of this size exists"));

        Assert.AreSame(old.Surface, next.Surface);
        Assert.IsTrue(next.NeedsDraw, "a reused surface holds old pixels, so the new holder draws");
        Assert.AreEqual(0, table.SpareCount);
    }

    [TestMethod]
    public void C738_a_spare_of_another_size_is_not_reused()
    {
        var table = new SharedSurfaceTable<object>();
        SurfaceLease<object> old = table.Acquire(Key(), Create);
        table.Release(old);

        SurfaceLease<object> other = table.Acquire(Key(w: 1280, h: 720), Create);

        Assert.AreNotSame(old.Surface, other.Surface);
        Assert.AreEqual(1, table.SpareCount);
    }

    [TestMethod]
    public void C738_spares_never_exceed_the_bound_and_the_oldest_are_retired()
    {
        var table = new SharedSurfaceTable<object>();
        List<SurfaceLease<object>> leases = Enumerable.Range(0, 5).Select(i => table.Acquire(Key(take: i), Create)).ToList();
        foreach (SurfaceLease<object> lease in leases)
            table.Release(lease);

        Assert.AreEqual(SharedSurfaceTable<object>.DefaultMaxSpares, table.SpareCount);
        IReadOnlyList<object> retired = table.DrainRetired();
        Assert.HasCount(3, retired);
        Assert.AreSame(leases[0].Surface, retired[0], "the oldest spare is closed first");
        Assert.AreEqual(0, table.DrainRetired().Count, "drained surfaces are forgotten");
    }

    [TestMethod]
    public void C738_live_surfaces_follow_layers_not_screens_and_a_finished_transition_frees_the_back_surface()
    {
        var table = new SharedSurfaceTable<object>();
        const int layers = 22;
        const int screens = 3;
        List<SurfaceLease<object>> leases = [];
        for (int layer = 0; layer < layers; layer++)
        {
            for (int screen = 0; screen < screens; screen++)
                leases.Add(table.Acquire(Key(layer: "l" + layer), Create));
        }

        Assert.AreEqual(layers, table.InUseCount, "22 layers on 3 screens of one size use 22 surfaces, not 66");

        // A retake: every screen draws take 2 (the back surface), then the transition ends and every screen releases take 1.
        List<SurfaceLease<object>> next = [];
        for (int layer = 0; layer < layers; layer++)
        {
            for (int screen = 0; screen < screens; screen++)
                next.Add(table.Acquire(Key(layer: "l" + layer, take: 2), Create));
        }

        Assert.AreEqual(layers * 2, table.InUseCount, "the peak is two surfaces for each layer while it transitions");
        foreach (SurfaceLease<object> lease in leases)
            table.Release(lease);

        Assert.AreEqual(layers, table.InUseCount);
        Assert.AreEqual(SharedSurfaceTable<object>.DefaultMaxSpares, table.SpareCount);
    }

    [TestMethod]
    public void I159_after_a_device_replacement_old_surfaces_stay_with_their_holders_and_are_never_reused()
    {
        var table = new SharedSurfaceTable<object>();
        SurfaceLease<object> a = table.Acquire(Key(), Create);
        SurfaceLease<object> idle = table.Acquire(Key(take: 9), Create);
        table.Release(idle);
        Assert.AreEqual(1, table.SpareCount);

        int generation = table.AdvanceGeneration();

        Assert.AreEqual(0, table.SpareCount, "a spare of the lost device is retired");
        Assert.AreEqual(1, table.RetiredCount);
        Assert.AreEqual(1, table.HolderCount(Key()), "the holder of the old surface still has it until it redraws");
        SurfaceLease<object> fresh = table.Acquire(Key(generation: generation), Create);
        Assert.AreNotSame(a.Surface, fresh.Surface);
        Assert.IsTrue(fresh.NeedsDraw);

        table.Release(a);
        Assert.AreEqual(0, table.SpareCount, "a surface of an older generation is not kept as a spare");
        Assert.AreEqual(2, table.RetiredCount);
    }

    [TestMethod]
    public void I159_a_failed_draw_leaves_the_next_holder_to_draw()
    {
        var table = new SharedSurfaceTable<object>();
        SurfaceLease<object> first = table.Acquire(Key(), Create);
        SurfaceLease<object> second = table.Acquire(Key(), Create);

        Assert.IsTrue(second.NeedsDraw, "no one marked the surface drawn");
        Assert.IsFalse(first.IsReleased);
    }

    [TestMethod]
    public void I159_idle_surfaces_are_drained_when_the_last_screen_leaves_the_compositor()
    {
        var table = new SharedSurfaceTable<object>();
        SurfaceLease<object> kept = table.Acquire(Key(take: 1), Create);
        SurfaceLease<object> idle = table.Acquire(Key(take: 2), Create);
        table.Release(idle);

        IReadOnlyList<object> drained = table.DrainIdle();

        Assert.AreSame(idle.Surface, Assert.ContainsSingle(drained));
        Assert.AreEqual(1, table.InUseCount);
        Assert.IsFalse(kept.IsReleased);
    }
}

[TestClass]
public sealed class KeyedResourceLeasesTests
{
    [TestMethod]
    public void I159_one_resource_for_each_key_returned_only_to_the_last_holder()
    {
        var leases = new KeyedResourceLeases<string, object>();
        int created = 0;
        object a = leases.Acquire("compositor", _ => { created++; return new object(); });
        object b = leases.Acquire("compositor", _ => { created++; return new object(); });
        object other = leases.Acquire("other", _ => new object());

        Assert.AreEqual(1, created);
        Assert.AreSame(a, b);
        Assert.AreNotSame(a, other);
        Assert.IsNull(leases.Release("compositor"));
        Assert.AreSame(a, leases.Release("compositor"));
        Assert.AreEqual(1, leases.Count);
        Assert.IsNull(leases.Release("compositor"), "an unknown key returns nothing");
    }

    [TestMethod]
    public void I159_a_key_that_left_gets_a_new_resource()
    {
        var leases = new KeyedResourceLeases<string, object>();
        object first = leases.Acquire("k", _ => new object());
        leases.Release("k");

        Assert.AreNotSame(first, leases.Acquire("k", _ => new object()));
    }
}
