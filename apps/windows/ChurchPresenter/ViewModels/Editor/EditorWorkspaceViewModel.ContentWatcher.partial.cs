using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    private void ContentChanges_Changed(object? sender, ContentChangeEvent change)
    {
        // The content watcher raises this on a file-system thread. A reload raises PropertyChanged, which WinUI accepts only on the UI thread.
        // Without a window there is no UI thread to reload on, so the change is skipped instead of reloading on the file-system thread.
        if (_detached)
            return;

        Microsoft.UI.Dispatching.DispatcherQueue? dispatcher = App.MainWindow?.DispatcherQueue;
        if (dispatcher == null)
            return;

        if (!dispatcher.HasThreadAccess)
        {
            dispatcher.TryEnqueue(() => ContentChanges_Changed(sender, change));
            return;
        }

        if (_shell == null || Project == null || IsDirty || string.IsNullOrWhiteSpace(_currentPath))
            return;

        if (!_shell.IsExternalChangeOf(CurrentDocument(), change))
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
}
