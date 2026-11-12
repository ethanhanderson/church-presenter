using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.ViewModels;

public partial class ShowViewModel
{
    private int _externalCatalogRefreshQueued;

    private void ContentChanges_Changed(object? sender, ContentChangeEvent change)
    {
        if (change.Source is nameof(PresentationCommitService) or nameof(CatalogService) or SidebarCatalogCommands.ChangeSource)
            return;

        RunOnUiThread(() => _ = HandleContentChangeSafeAsync(change), "content-change");
    }

    private async Task HandleContentChangeSafeAsync(ContentChangeEvent change)
    {
        try
        {
            await HandleContentChangeAsync(change).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to apply external content change {Kind} for {SubjectId}.",
                change.Kind,
                change.SubjectId);
        }
    }

    private async Task HandleContentChangeAsync(ContentChangeEvent change)
    {
        switch (change.Kind)
        {
            case ContentChangeKind.CatalogRefreshed:
            case ContentChangeKind.PresentationAdded:
            case ContentChangeKind.PresentationDeleted:
            case ContentChangeKind.PresentationRenamed:
                await RefreshCatalogCoalescedAsync().ConfigureAwait(true);
                break;

            case ContentChangeKind.PresentationUpdated:
            case ContentChangeKind.PresentationChanged:
                if (IsOpenPresentationChange(change))
                    await RefreshOpenPresentationFromDiskAsync().ConfigureAwait(true);
                break;
        }
    }

    // One catalog save rewrites every library and playlist file, and the watcher reports each file. Without this guard the
    // deck rebuilt once per file (dozens of rebuilds in seconds, which crashed the app). A refresh that is already waiting
    // for the reload gate covers every event that arrives before it starts.
    private async Task RefreshCatalogCoalescedAsync()
    {
        if (Interlocked.Exchange(ref _externalCatalogRefreshQueued, 1) == 1)
            return;

        await RefreshCatalogAsync(ContentMaintenanceTrigger.ExternalSync).ConfigureAwait(true);
    }

    private bool IsOpenPresentationChange(ContentChangeEvent change)
    {
        var openPath = GetCurrentOpenPresentationPath();
        if (string.IsNullOrWhiteSpace(openPath) || string.IsNullOrWhiteSpace(change.SubjectId))
            return false;

        var resolvedOpen = _content.ResolvePresentationPath(openPath);
        var resolvedChange = _content.ResolvePresentationPath(change.SubjectId);
        return string.Equals(resolvedOpen, resolvedChange, StringComparison.OrdinalIgnoreCase);
    }
}
