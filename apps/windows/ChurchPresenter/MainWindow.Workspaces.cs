using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Pages.Edit;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.Storage.Pickers;

namespace ChurchPresenter;

/// <summary>
/// The way to another workspace, for Settings › Library. The other one opens in this window. Nothing of the one before it stays: no undo step, no open tab,
/// no search and no copied style can take its content to the other one.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The name of the open workspace, in the taskbar and in Alt+Tab. Settings › Library has the rest about it.</summary>
    void ShowWorkspace() => Title = $"{AppLibrary.Workspace?.Name ?? Path.GetFileName(AppLibrary.Folder)} - ChurchPresenter";

    void FollowWorkspace()
    {
        void Later() => DispatcherQueue.TryEnqueue(ShowWorkspace);
        AppLibrary.StatusChanged += Later;
        Closed += (_, _) => AppLibrary.StatusChanged -= Later;
        ShowWorkspace();
        // The title bar control gives the window its own title when it loads.
        if (Content is FrameworkElement root) root.Loaded += (_, _) => Later();
    }

    public async Task NewWorkspaceAsync()
    {
        if (await WorkspaceDialog.NewAsync(Content.XamlRoot) is { } made) await SwitchToAsync(made);
    }

    public async Task RenameWorkspaceAsync()
    {
        if (AppLibrary.Workspace is not { } now || await WorkspaceDialog.RenameAsync(Content.XamlRoot, now) is null) return;
        AppLibrary.ReadWorkspace();
    }

    /// <summary>Puts a folder that the user picks in the list, and opens it. In place of a workspace that is gone, when <paramref name="lost"/> names one.</summary>
    public async Task AddWorkspaceAsync(Workspace? lost = null)
    {
        if (await Ask.FolderAsync(Root, PickerLocationId.ComputerFolder) is not { } folder) return;
        Workspace added;
        try
        {
            added = Workspaces.Add(folder, lost);
        }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { await Tell("That folder cannot be a workspace", x.Message); return; }
        await SwitchToAsync(added);
    }

    static Style DialogStyle => (Style)Application.Current.Resources["DefaultContentDialogStyle"];
    static TextBlock Words(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    Task<ContentDialogResult> Tell(string title, string text) =>
        new ContentDialog { XamlRoot = Content.XamlRoot, Title = title, Content = Words(text), CloseButtonText = "OK", Style = DialogStyle, RequestedTheme = App.Theme }.AskAsync(now: true);

    /// <summary>
    /// Opens another workspace in place of this one, in this window. Ensures: this one closes only when the other one was read, all changes are saved,
    /// and the user agreed when something is live. Each "no" and each problem leaves everything as it is.
    /// </summary>
    public async Task SwitchToAsync(Workspace to)
    {
        if (Workspaces.Same(to.Folder, AppLibrary.Folder) && to.IsHere) return;
        if (!to.IsHere) { await AddWorkspaceAsync(to); return; }
        if (_closing || _askingClose) return;
        _askingClose = true;
        try
        {
            if (AppInstance.GetInstances().FirstOrDefault(i => !i.IsCurrent && i.Key == AgentProtocol.KeyOf(to.Folder)) is { } other)
            {
                // One that works for an agent makes room. One with a window comes to the front, and this window stays too.
                if (!await AgentServer.EndOtherAsync(to.Folder, other.ProcessId) && await Task.Run(() => Program.HandOver(other, to.Folder))) return;
            }
            else if (Workspaces.IsInUse(to.Folder))
            {
                await Tell($"“{to.Name}” is in use", "Another computer or another program has it open. Close it there, and try again.");
                return;
            }
            ShowNote($"Opening “{to.Name}”…");
            var paths = LibraryPaths.Resolve(["--workspace", to.Folder]);
            try { await AppLibrary.ReadAheadAsync(paths); }
            catch (Exception x) when (x is LibraryInUseException or LibraryTooNewException || AppLibrary.IsDiskError(x))
            {
                await Tell($"“{to.Name}” did not open", x.Message);
                return;
            }
            bool isOpen = false;
            try
            {
                if (!await LeaveAsync(to)) return;
                if (!await AgentCommands.One.WaitAsync(TimeSpan.FromSeconds(5))) { await Tell("An agent is not finished", $"It still changes this workspace. Open “{to.Name}” again in a moment."); return; }
                try
                {
                    if (Program.Claim(to.Folder) is not null) { await Tell($"“{to.Name}” is in use", "Another window of ChurchPresenter just opened it."); return; }
                    isOpen = true;
                    await LeavePage();
                    App.Switch(paths);
                }
                finally { AgentCommands.One.Release(); }
            }
            finally { if (!isOpen) AppLibrary.DropAhead(); }
        }
        finally { _askingClose = false; }
    }

    /// <summary>Takes the page out of the window. Ensures: no page listens when the library closes, so none shows or saves a library that is half there.</summary>
    async Task LeavePage()
    {
        ContentFrame.Navigate(typeof(Page), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
        await LeaveBox(); // Unloaded comes after the page is gone.
    }

    /// <summary>Shows a library that took the place of the one before it, as a new start does.</summary>
    internal void StartAgain()
    {
        EditSession.CloseAll();
        ShowPage.ForgetPlace();
        LibraryBrowser.ForgetFolder();
        ObjectSelection.ForgetStyle();
        StepCommands.ForgetCopied();
        MediaImport.Dismiss();
        foreach (var run in _live.CaptureRuns.ToList()) _live.ForgetCapture(run);
        ClearSearch();
        _beforeSearch = null;
        _watched.RemoveWhere(m => !_live.Macros.Contains(m));
        (_reportRead, _backupErrorRead, _screensRead, _troubleRead) = (false, "", "", "");
        CloseShaderBar();
        _slowRead.Clear();
        ShowLibraryState();
        ShowScreensState();
        ShowCaptureState();
        ShowWorkspace();
        GoTo("show");
        // No selection change comes when Show was selected before.
        if (ContentFrame.CurrentSourcePageType != typeof(ShowPage)) ContentFrame.Navigate(typeof(ShowPage));
        // The pages that were open before show what is gone.
        ContentFrame.BackStack.Clear();
        ShowNote(AppLibrary.Store is null ? "The workspace did not open" : $"“{AppLibrary.Workspace?.Name}” is open");
        AskSetup();
    }
}
