using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.ViewModels;

public partial class ShowViewModel
{
    private int _externalCatalogRefreshQueued;

    // Theme edits change slide renders without stamping slide UpdatedAt, so the next return to Show redraws every open slide.
    private bool _themeChangedSinceShowReturn;

    /// <summary>
    /// Reloads the open presentation when Show comes back on screen.
    /// Ensures: re-renders only slides whose <c>UpdatedAt</c> changed, unless a theme changed since the last return; an
    /// unchanged presentation draws no slide (I177). Files edited outside the app reach the deck through the watcher instead.
    /// </summary>
    public Task RefreshOpenPresentationOnShowReturnAsync()
    {
        bool redrawAll = _themeChangedSinceShowReturn;
        _themeChangedSinceShowReturn = false;
        return RefreshOpenPresentationFromDiskAsync(redrawAll);
    }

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
            case ContentChangeKind.PresentationRenamed:
                await RefreshCatalogCoalescedAsync().ConfigureAwait(true);
                break;

            // A folder removed outside the app must not stay open: Editor and Reflow would open a path with no files.
            case ContentChangeKind.PresentationDeleted:
                await CloseRemovedOpenPresentationAsync().ConfigureAwait(true);
                await RefreshCatalogCoalescedAsync().ConfigureAwait(true);
                break;

            case ContentChangeKind.PresentationUpdated:
            case ContentChangeKind.PresentationChanged:
                if (IsOpenPresentationChange(change))
                    await RefreshOpenPresentationFromDiskAsync().ConfigureAwait(true);
                break;

            case ContentChangeKind.SupportRecordChanged:
                await ReloadShowConfigurationAsync(change).ConfigureAwait(true);
                break;

            case ContentChangeKind.ThemeChanged:
                _themeChangedSinceShowReturn = true;
                break;
        }
    }

    // Configurations/Show.json changed on disk (the watcher's "show" record): reload the macro library from it, then rebuild the
    // Show controls panels, so macros, props, timers, and messages edited outside the app show without a relaunch (C801).
    private async Task ReloadShowConfigurationAsync(ContentChangeEvent change)
    {
        if (!string.Equals(change.SubjectId, "show", StringComparison.OrdinalIgnoreCase))
            return;

        await _macroLibrary.LoadAsync().ConfigureAwait(true);
        await LoadShowControlsAsync().ConfigureAwait(true);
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
