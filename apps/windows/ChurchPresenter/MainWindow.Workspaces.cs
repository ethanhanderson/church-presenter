using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Storage;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.Storage.Pickers;

namespace ChurchPresenter;

/// <summary>
/// The workspace button of the title bar, and the way to another workspace. A switch closes this window as its close button does and starts the app
/// again, so no undo step, no open tab and no search can take content of one workspace to another one.
/// </summary>
public sealed partial class MainWindow
{
    void FollowWorkspace()
    {
        void Later() => DispatcherQueue.TryEnqueue(ShowWorkspace);
        AppLibrary.StatusChanged += Later;
        Closed += (_, _) => AppLibrary.StatusChanged -= Later;
        ShowWorkspace();
    }

    void ShowWorkspace()
    {
        var w = AppLibrary.Workspace;
        WorkspaceText.Text = w?.Name ?? Path.GetFileName(AppLibrary.Folder);
        // A name such as "Training" does not say that the content is not real.
        WorkspaceNote.Text = w is null ? "Folder" : "Demo";
        WorkspaceNote.Visibility = Ui.Vis(w is null || w.IsDemo && !w.Name.Contains("demo", StringComparison.CurrentCultureIgnoreCase));
        var kind = w is null ? "Library folder" : w.IsDemo ? "Demo workspace" : "Workspace";
        AutomationProperties.SetName(WorkspaceButton, $"{kind}: {WorkspaceText.Text}");
        ToolTipService.SetToolTip(WorkspaceButton, $"{kind}: {WorkspaceText.Text}\n{AppLibrary.Folder}");
    }

    void OnWorkspaceMenuOpening(object? sender, object e)
    {
        void Add(string text, string glyph, Action run, bool on = true)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = on };
            item.Click += (_, _) => run();
            WorkspaceMenu.Items.Add(item);
        }
        WorkspaceMenu.Items.Clear();
        if (AppLibrary.Workspace is not { } now)
        {
            WorkspaceMenu.Items.Add(new MenuFlyoutItem { Text = "This window was started for one folder", IsEnabled = false });
            Add("Open the folder", "\uE8B7", () => Ask.ShowInExplorer(AppLibrary.Folder), Directory.Exists(AppLibrary.Folder));
            return;
        }
        foreach (var w in Workspaces.All())
        {
            var note = !w.IsHere ? "Not found" : w.IsDemo ? "Demo" : "";
            var item = new RadioMenuFlyoutItem { Text = w.Name, GroupName = "Workspace", IsChecked = Workspaces.Same(w.Folder, now.Folder), KeyboardAcceleratorTextOverride = note };
            AutomationProperties.SetName(item, note.Length > 0 ? $"{w.Name}, {note}" : w.Name);
            item.Click += (_, _) => _ = SwitchToAsync(w);
            WorkspaceMenu.Items.Add(item);
        }
        WorkspaceMenu.Items.Add(new MenuFlyoutSeparator());
        Add("New workspace…", "\uE710", () => _ = NewWorkspaceAsync());
        Add("Rename this workspace…", "\uE8AC", () => _ = RenameWorkspaceAsync(), now.IsHere);
        Add("Manage workspaces…", "\uE713", () => OpenSettings(typeof(LibrarySettingsPage)));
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
    /// Opens another workspace in place of this one. Ensures: nothing closes here before the other one is known to be there, all changes are saved,
    /// and the user agreed when something is live. Each "no" leaves everything as it is.
    /// </summary>
    public async Task SwitchToAsync(Workspace to)
    {
        if (Workspaces.Same(to.Folder, AppLibrary.Folder) && to.IsHere) return;
        if (!to.IsHere) { await FindLost(to); return; }
        // A window of this computer that has it comes to the front. Another computer does not.
        if (Workspaces.IsInUse(to.Folder) && AppInstance.GetInstances().All(i => i.Key != AgentProtocol.KeyOf(to.Folder)))
        {
            await Tell($"“{to.Name}” is in use", "Another computer or another program has it open. Close it there, and try again.");
            return;
        }
        if (_closing || _askingClose) return;
        _askingClose = true;
        try
        {
            if (!await LeaveAsync(to)) return;
            App.Next = (to, PlaceNow());
            _closing = true;
            Close();
        }
        finally { _askingClose = false; }
    }

    async Task FindLost(Workspace lost)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot, Title = $"“{lost.Name}” was not found", Content = Words($"It was in {lost.Folder}. Connect its disk and try again, or find the folder if it was moved."),
            PrimaryButtonText = "Find the folder…", SecondaryButtonText = "Remove from the list", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, Style = DialogStyle, RequestedTheme = App.Theme,
        };
        switch (await dialog.AskAsync(now: true))
        {
            case ContentDialogResult.Primary: await AddWorkspaceAsync(lost); break;
            case ContentDialogResult.Secondary: Ask.Try("Remove from the list", () => Workspaces.Forget(lost)); break;
        }
    }

    // ---- The place of the window ----

    /// <summary>The place for the next window, as an argument of the app.</summary>
    string PlaceNow()
    {
        var (at, size) = (AppWindow.Position, AppWindow.Size);
        bool full = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{at.X},{at.Y},{size.Width},{size.Height},{(full ? 1 : 0)}");
    }

    /// <summary>Puts the window where the one of the last workspace was. False when the start names no place, or one that is on no display now.</summary>
    bool TakePlace()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, App.Place);
        if (i < 0 || i + 1 >= args.Length || args[i + 1].Split(',').Select(t => int.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : -1).ToArray() is not [var x, var y, > 0 and var w, > 0 and var h, var full]) return false;
        if (DisplayArea.GetFromRect(new(x, y, w, h), DisplayAreaFallback.None) is null) return false;
        if (full == 1)
        {
            // The place of a maximized window is a little larger than its display.
            AppWindow.Move(new(x + w / 4, y + h / 4));
            (AppWindow.Presenter as OverlappedPresenter)?.Maximize();
        }
        else AppWindow.MoveAndResize(new(x, y, w, h));
        return true;
    }
}
