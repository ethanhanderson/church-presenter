using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

public sealed class LayerInlineRenameTests
{
    [Fact]
    public void Decide_confirm_commits_changed_non_empty_name()
    {
        LayerInlineRename.Decide("Title", "Verse", InlineRenameCloseTrigger.Confirm)
            .Should().Be(InlineRenameCloseAction.Commit);
    }

    [Theory]
    [InlineData(InlineRenameCloseTrigger.Cancel)]
    [InlineData(InlineRenameCloseTrigger.LightDismiss)]
    public void Decide_cancel_and_light_dismiss_never_write(InlineRenameCloseTrigger trigger)
    {
        LayerInlineRename.Decide("Title", "Verse", trigger)
            .Should().Be(InlineRenameCloseAction.Cancel);
    }

    [Theory]
    [InlineData("Title")]
    [InlineData("  Title  ")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Decide_confirm_cancels_empty_or_unchanged_name(string? draft)
    {
        LayerInlineRename.Decide("Title", draft, InlineRenameCloseTrigger.Confirm)
            .Should().Be(InlineRenameCloseAction.Cancel);
    }

    [Fact]
    public void Decide_confirm_treats_case_change_as_commit()
    {
        LayerInlineRename.Decide("Title", "title", InlineRenameCloseTrigger.Confirm)
            .Should().Be(InlineRenameCloseAction.Commit);
    }

    [Theory]
    [InlineData("LayerNameText", true)]
    [InlineData("LayerRenameBox", false)]
    [InlineData("LayerVisibilityToggle", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsNameTextDoubleTapSource_only_matches_name_text(string? automationId, bool expected)
    {
        LayerInlineRename.IsNameTextDoubleTapSource(automationId).Should().Be(expected);
    }

    [Theory]
    [InlineData(InlineRenameCloseTrigger.Confirm, true)]
    [InlineData(InlineRenameCloseTrigger.Cancel, true)]
    [InlineData(InlineRenameCloseTrigger.LightDismiss, false)]
    public void ShouldRestoreListFocus_only_for_explicit_close(InlineRenameCloseTrigger trigger, bool expected)
    {
        LayerInlineRename.ShouldRestoreListFocus(trigger).Should().Be(expected);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void CanClose_blocks_reentrant_and_idle_closes(bool isRenaming, bool isCommitting, bool expected)
    {
        LayerInlineRename.CanClose(isRenaming, isCommitting).Should().Be(expected);
    }
}
