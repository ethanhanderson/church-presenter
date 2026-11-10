using Windows.Storage;
using Windows.Storage.AccessCache;

using Microsoft.Windows.Storage.Pickers;

namespace ChurchPresenter.Views;

/// <summary>
/// Host-only Windows App SDK pickers for Settings (REQ-WIN-023, REQ-ADM-015).
/// Uses <see cref="Microsoft.Windows.Storage.Pickers"/> with the main window id — no HWND interop.
/// Remembered picks go on FutureAccessList so packaged identity keeps access (REQ-ADM-015).
/// </summary>
internal static class SettingsStoragePickers
{
    public const string ContentRootAccessToken = "content-root";
    public const string MailboxAccessToken = "mailbox";

    public static async Task<string?> PickFolderAsync(
        string commitButtonText = "Select folder",
        string? futureAccessToken = null)
    {
        if (App.MainWindow is null)
            return null;

        var picker = new FolderPicker(App.MainWindow.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            CommitButtonText = commitButtonText,
            ViewMode = PickerViewMode.List,
        };

        var result = await picker.PickSingleFolderAsync();
        if (string.IsNullOrWhiteSpace(result?.Path))
            return null;

        await RememberFolderAsync(result.Path, futureAccessToken).ConfigureAwait(true);
        return result.Path;
    }

    public static async Task<string?> PickFileAsync(string commitButtonText = "Relink")
    {
        if (App.MainWindow is null)
            return null;

        var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            CommitButtonText = commitButtonText,
            ViewMode = PickerViewMode.List,
        };

        var result = await picker.PickSingleFileAsync();
        if (string.IsNullOrWhiteSpace(result?.Path))
            return null;

        await RememberFileAsync(result.Path).ConfigureAwait(true);
        return result.Path;
    }

    private static async Task RememberFolderAsync(string path, string? accessToken)
    {
        try
        {
            StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(path);
            if (!string.IsNullOrWhiteSpace(accessToken))
                StorageApplicationPermissions.FutureAccessList.AddOrReplace(accessToken, folder);
            else
                StorageApplicationPermissions.FutureAccessList.Add(folder);

            StorageApplicationPermissions.MostRecentlyUsedList.Add(folder);
        }
        catch (Exception)
        {
            // Unpackaged runs and some cloud placeholders cannot enter the access cache.
        }
    }

    private static async Task RememberFileAsync(string path)
    {
        try
        {
            StorageFile file = await StorageFile.GetFileFromPathAsync(path);
            StorageApplicationPermissions.MostRecentlyUsedList.Add(file);
        }
        catch (Exception)
        {
        }
    }
}
