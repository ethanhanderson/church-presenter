using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.App.Tests.Services.Settings;

[TestClass]
public class RecentPicksTests
{
    [TestMethod]
    public void Push_puts_the_choice_first_and_removes_an_earlier_copy()
    {
        var state = new RecentFilesState();
        RecentPicks.Push(state, "look-theme:audience", "a");
        RecentPicks.Push(state, "look-theme:audience", "b");
        RecentPicks.Push(state, "look-theme:audience", "A");

        Assert.AreSequenceEqual(new[] { "A", "b" }, RecentPicks.Get(state, "look-theme:audience"));
    }

    [TestMethod]
    public void Push_keeps_at_most_the_limit_and_leaves_other_pickers_alone()
    {
        var state = new RecentFilesState();
        RecentPicks.Push(state, "look-theme:stream", "x");
        for (int i = 0; i < RecentPicks.MaxPerPicker + 3; i++)
            RecentPicks.Push(state, "look-theme:audience", $"t{i}");

        IReadOnlyList<string> picks = RecentPicks.Get(state, "look-theme:audience");
        Assert.AreEqual(RecentPicks.MaxPerPicker, picks.Count);
        Assert.AreEqual($"t{RecentPicks.MaxPerPicker + 2}", picks[0]);
        Assert.AreSequenceEqual(new[] { "x" }, RecentPicks.Get(state, "look-theme:stream"));
    }

    [TestMethod]
    public void Get_returns_empty_for_an_unknown_picker()
    {
        Assert.IsEmpty(RecentPicks.Get(new RecentFilesState(), "look-theme:none"));
    }
}
