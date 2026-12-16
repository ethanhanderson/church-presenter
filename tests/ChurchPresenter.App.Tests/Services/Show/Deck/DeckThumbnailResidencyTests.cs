using ChurchPresenter.Services.Show.Deck;

namespace ChurchPresenter.App.Tests.Services.Show.Deck;

/// <summary>The memory policy of the slide deck image cache (I179).</summary>
[TestClass]
public sealed class DeckThumbnailResidencyTests
{
    [TestMethod]
    public void I179_unpinned_images_stay_within_the_budget_least_recent_first()
    {
        var residency = new DeckThumbnailResidency(unpinnedBudgetBytes: 300);
        residency.Add("a", 100);
        residency.Add("b", 100);
        residency.Add("c", 100);
        residency.Touch("a");

        IReadOnlyList<string> evicted = residency.Add("d", 100);

        CollectionAssert.AreEqual(new[] { "b" }, evicted.ToArray());
        Assert.AreEqual(300, residency.UnpinnedBytes);
        Assert.IsTrue(residency.Contains("a"));
    }

    [TestMethod]
    public void I179_pinned_images_are_never_evicted_and_do_not_count_against_the_budget()
    {
        var residency = new DeckThumbnailResidency(unpinnedBudgetBytes: 100);
        residency.Pin(["p1", "p2", "p3"]);
        residency.Add("p1", 500);
        residency.Add("p2", 500);
        residency.Add("p3", 500);
        residency.Add("x", 100);

        IReadOnlyList<string> evicted = residency.Add("y", 100);

        CollectionAssert.AreEqual(new[] { "x" }, evicted.ToArray());
        Assert.AreEqual(1600, residency.ResidentBytes);
        Assert.AreEqual(100, residency.UnpinnedBytes);
    }

    [TestMethod]
    public void I179_an_unpin_evicts_old_images_over_the_budget()
    {
        var residency = new DeckThumbnailResidency(unpinnedBudgetBytes: 150);
        residency.Pin(["a", "b"]);
        residency.Add("a", 100);
        residency.Add("b", 100);

        IReadOnlyList<string> evicted = residency.Pin(["c"]);

        CollectionAssert.AreEqual(new[] { "a" }, evicted.ToArray());
        Assert.AreEqual(100, residency.UnpinnedBytes);
    }

    [TestMethod]
    public void A_new_image_larger_than_the_budget_is_kept_alone()
    {
        var residency = new DeckThumbnailResidency(unpinnedBudgetBytes: 100);
        residency.Add("small", 50);

        IReadOnlyList<string> evicted = residency.Add("big", 400);

        CollectionAssert.AreEqual(new[] { "small" }, evicted.ToArray());
        Assert.IsTrue(residency.Contains("big"));
    }

    [TestMethod]
    public void A_replaced_image_takes_its_new_cost()
    {
        var residency = new DeckThumbnailResidency(unpinnedBudgetBytes: 1000);
        residency.Add("a", 100);
        residency.Add("a", 300);

        Assert.AreEqual(1, residency.Count);
        Assert.AreEqual(300, residency.ResidentBytes);
    }

    [TestMethod]
    public void Remove_prefix_drops_every_size_of_one_slide()
    {
        var residency = new DeckThumbnailResidency();
        residency.Pin(["s1|706x397"]);
        residency.Add("s1|706x397", 10);
        residency.Add("s1|834x469", 20);
        residency.Add("s2|706x397", 30);

        IReadOnlyList<string> removed = residency.RemovePrefix("s1|");

        Assert.HasCount(2, removed);
        Assert.AreEqual(30, residency.ResidentBytes);
        Assert.AreEqual(30, residency.UnpinnedBytes);
    }
}
