using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Show;

namespace ChurchPresenter.App.Tests.Services.Show;

/// <summary>Unit tests for <see cref="OperatorAlertBoard"/> and <see cref="OperatorAlertSlot"/>: one status icon per place (I175).</summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class OperatorAlertBoardTests
{
    [TestMethod]
    public void I175_every_area_has_its_own_slot()
    {
        var board = new OperatorAlertBoard();
        var slots = Enum.GetValues<OperatorAlertArea>().Select(board.Slot).ToList();

        Assert.HasCount(slots.Count, slots.Distinct(), "two areas sharing a slot would show one issue in two places");
    }

    [TestMethod]
    public void I175_a_report_lights_only_its_area()
    {
        var board = new OperatorAlertBoard();
        OperatorAlert alert = OperatorAlert.Failure("Take rejected.");

        board.Report(OperatorAlertArea.ShowDeck, alert);

        Assert.AreSame(alert, board.ShowDeck.Current);
        foreach (OperatorAlertArea other in Enum.GetValues<OperatorAlertArea>().Where(area => area != OperatorAlertArea.ShowDeck))
            Assert.IsFalse(board.Slot(other).HasAlert, $"{other} must stay dark");
    }

    [TestMethod]
    public void I175_a_new_issue_replaces_the_old_one()
    {
        var slot = new OperatorAlertSlot();
        OperatorAlert newer = OperatorAlert.ActionNeeded("Open a presentation first.");

        slot.Raise(OperatorAlert.Failure("Could not save."));
        slot.Raise(newer);

        Assert.AreSame(newer, slot.Current);
    }

    [TestMethod]
    public void I175_clear_empties_the_slot_of_its_area_only()
    {
        var board = new OperatorAlertBoard();
        board.Report(OperatorAlertArea.MediaDrawer, OperatorAlert.Failure("Media not played."));
        board.Report(OperatorAlertArea.Looks, OperatorAlert.Failure("Could not switch the Look."));

        board.Clear(OperatorAlertArea.MediaDrawer);

        Assert.IsFalse(board.MediaDrawer.HasAlert);
        Assert.IsTrue(board.Looks.HasAlert, "a success in one area must not clear another area");
    }

    [TestMethod]
    public void I175_each_report_raises_a_change_and_clear_of_an_empty_slot_raises_none()
    {
        var slot = new OperatorAlertSlot();
        var changes = new List<string?>();
        slot.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        slot.Clear();
        Assert.IsEmpty(changes, "clearing an empty slot changes nothing");

        slot.Raise(OperatorAlert.Failure("Could not save."));
        slot.Raise(OperatorAlert.Failure("Could not save."));
        slot.Clear();

        CollectionAssert.AreEqual(
            new[]
            {
                nameof(OperatorAlertSlot.Current), nameof(OperatorAlertSlot.HasAlert),
                nameof(OperatorAlertSlot.Current),
                nameof(OperatorAlertSlot.Current), nameof(OperatorAlertSlot.HasAlert),
            },
            changes);
    }

    [TestMethod]
    public void I175_an_unknown_area_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OperatorAlertBoard().Slot((OperatorAlertArea)999));
    }

    [TestMethod]
    public void I175_a_slot_rejects_a_null_alert()
    {
        Assert.Throws<ArgumentNullException>(() => new OperatorAlertSlot().Raise(null!));
    }
}
