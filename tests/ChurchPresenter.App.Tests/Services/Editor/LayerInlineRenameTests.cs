using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestClass]
public sealed class LayerInlineRenameTests
{
    [TestMethod]
    public void Decide_confirm_commits_changed_non_empty_name()
    {
        Assert.AreEqual(InlineRenameCloseAction.Commit, LayerInlineRename.Decide("Title", "Verse", InlineRenameCloseTrigger.Confirm));
    }

    [TestMethod]
    [DataRow(InlineRenameCloseTrigger.Cancel)]
    [DataRow(InlineRenameCloseTrigger.LightDismiss)]
    public void Decide_cancel_and_light_dismiss_never_write(InlineRenameCloseTrigger trigger)
    {
        Assert.AreEqual(InlineRenameCloseAction.Cancel, LayerInlineRename.Decide("Title", "Verse", trigger));
    }

    [TestMethod]
    [DataRow("Title")]
    [DataRow("  Title  ")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(null)]
    public void Decide_confirm_cancels_empty_or_unchanged_name(string? draft)
    {
        Assert.AreEqual(InlineRenameCloseAction.Cancel, LayerInlineRename.Decide("Title", draft, InlineRenameCloseTrigger.Confirm));
    }

    [TestMethod]
    public void Decide_confirm_treats_case_change_as_commit()
    {
        Assert.AreEqual(InlineRenameCloseAction.Commit, LayerInlineRename.Decide("Title", "title", InlineRenameCloseTrigger.Confirm));
    }

    [TestMethod]
    [DataRow("LayerNameText", true)]
    [DataRow("LayerRenameBox", false)]
    [DataRow("LayerVisibilityToggle", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void IsNameTextDoubleTapSource_only_matches_name_text(string? automationId, bool expected)
    {
        Assert.AreEqual(expected, LayerInlineRename.IsNameTextDoubleTapSource(automationId));
    }

    [TestMethod]
    [DataRow(InlineRenameCloseTrigger.Confirm, true)]
    [DataRow(InlineRenameCloseTrigger.Cancel, true)]
    [DataRow(InlineRenameCloseTrigger.LightDismiss, false)]
    public void ShouldRestoreListFocus_only_for_explicit_close(InlineRenameCloseTrigger trigger, bool expected)
    {
        Assert.AreEqual(expected, LayerInlineRename.ShouldRestoreListFocus(trigger));
    }

    [TestMethod]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(false, false, false)]
    [DataRow(false, true, false)]
    public void CanClose_blocks_reentrant_and_idle_closes(bool isRenaming, bool isCommitting, bool expected)
    {
        Assert.AreEqual(expected, LayerInlineRename.CanClose(isRenaming, isCommitting));
    }
}
