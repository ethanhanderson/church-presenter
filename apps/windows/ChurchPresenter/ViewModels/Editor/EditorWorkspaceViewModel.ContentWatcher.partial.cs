using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    private void ContentChanges_Changed(object? sender, ContentChangeEvent change)
    {
        if (change.Source == nameof(PresentationCommitService))
            return;

        if (change.Kind is not (ContentChangeKind.PresentationUpdated or ContentChangeKind.PresentationChanged))
            return;

        if (IsDirty || string.IsNullOrWhiteSpace(_currentPath))
            return;

        if (!IsCurrentPresentationChange(change))
            return;

        _ = ReloadSafeAsync();
    }

    private async Task ReloadSafeAsync()
    {
        try
        {
            await ReloadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Editor failed to reload presentation from external content change.");
        }
    }

    private bool IsCurrentPresentationChange(ContentChangeEvent change)
    {
        if (string.IsNullOrWhiteSpace(change.SubjectId))
            return false;

        var resolvedCurrent = _contentDirectories.ResolvePresentationPath(_currentPath!);
        var resolvedChange = _contentDirectories.ResolvePresentationPath(change.SubjectId);
        return string.Equals(resolvedCurrent, resolvedChange, StringComparison.OrdinalIgnoreCase);
    }
}
