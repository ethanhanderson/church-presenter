namespace ChurchPresenter.Services.Editor;

public enum InlineRenameCloseTrigger
{
    Confirm,
    Cancel,
    LightDismiss,
}

public enum InlineRenameCloseAction
{
    Commit,
    Cancel,
}

/// <summary>
/// Close policy for Object List inline rename.
/// Confirm (Enter) commits a real name change.
/// Cancel (Escape) and light-dismiss never write.
/// Empty or unchanged drafts never write.
/// </summary>
public static class LayerInlineRename
{
    public const string NameTextAutomationId = "LayerNameText";
    public const string RenameBoxAutomationId = "LayerRenameBox";

    public static InlineRenameCloseAction Decide(
        string originalName,
        string? draft,
        InlineRenameCloseTrigger trigger)
    {
        if (trigger is not InlineRenameCloseTrigger.Confirm)
            return InlineRenameCloseAction.Cancel;

        string trimmed = (draft ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)
            || string.Equals(trimmed, originalName, StringComparison.Ordinal))
        {
            return InlineRenameCloseAction.Cancel;
        }

        return InlineRenameCloseAction.Commit;
    }

    public static bool IsNameTextDoubleTapSource(string? automationId) =>
        string.Equals(automationId, NameTextAutomationId, StringComparison.Ordinal);

    public static bool ShouldRestoreListFocus(InlineRenameCloseTrigger trigger) =>
        trigger is InlineRenameCloseTrigger.Confirm or InlineRenameCloseTrigger.Cancel;

    public static bool CanClose(bool isRenaming, bool isCommitting) =>
        isRenaming && !isCommitting;
}
