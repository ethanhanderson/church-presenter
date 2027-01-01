using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;

namespace ChurchPresenter.Controls;

/// <summary>
/// The short questions of the library commands: a name, a yes, a file. They are flyouts beside the item, so they also work
/// inside the Library dialog, where WinUI allows no second dialog.
/// </summary>
public static class Ask
{
    /// <summary>
    /// Asks for a name in a flyout. Enter or the button accepts it; Escape or a click outside cancels.
    /// Ensures: <paramref name="done"/> gets a name that is not empty.
    /// </summary>
    public static void Name(FrameworkElement at, string header, string current, string action, Action<string> done)
    {
        var box = new TextBox { Header = header, Text = current };
        AutomationProperties.SetAutomationId(box, "AskName");
        Show(at, box, action, () => box.Text.Trim().Length > 0, () => done(box.Text.Trim()), flyout =>
        {
            box.TextChanged += (_, _) => flyout.Enable(box.Text.Trim().Length > 0);
            flyout.Flyout.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        });
    }

    /// <summary>Asks before a step that Ctrl+Z does not cover, or that other content feels.</summary>
    public static void Confirm(FrameworkElement at, string text, string action, Action done) =>
        Show(at, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, action, () => true, done,
            // Enter must not do what cannot be undone, so the focus starts on Cancel.
            open => open.Flyout.Opened += (_, _) => open.Cancel.Focus(FocusState.Programmatic));

    /// <summary>Deletes an item. When other content uses it, this first says what, because that content loses it.</summary>
    public static void Delete(FrameworkElement at, IContent item, Action delete)
    {
        void Go() => Try("Delete", delete);
        var used = AppLibrary.UsedBy(item.Id);
        if (used.Count == 0) { Go(); return; }
        var names = string.Join(", ", used.Take(4)) + (used.Count > 4 ? $" and {used.Count - 4} more" : "");
        var then = item switch { Theme => "those slides lose its style", Look => "every layer shows in its place", SavedStyle => "those objects keep their look, but no longer change with it",
            SlideGroup => "their slides keep the name and the color, but no longer change with it", SlideTag => "their slides keep the words, without the color", _ => "that content goes on without it" };
        Confirm(at, $"{names} {(used.Count == 1 ? "uses" : "use")} “{item.Name}”. If you delete it, {then}.", "Delete", Go);
    }

    /// <summary>The card of a list that shows this item, for a question beside it; the list itself when the card is not on screen.</summary>
    public static FrameworkElement CardOf(FrameworkElement list, object item)
    {
        FrameworkElement? In(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var child = VisualTreeHelper.GetChild(d, i);
                if (child is FrameworkElement f && (ReferenceEquals(f.Tag, item) || ReferenceEquals(f.DataContext, item))) return f;
                if (In(child) is { } found) return found;
            }
            return null;
        }
        return In(list) ?? list;
    }

    public sealed record Open(Flyout Flyout, Button Accept, Button Cancel) { public void Enable(bool on) => Accept.IsEnabled = on; }

    /// <summary>A flyout with this content, a button that accepts and one that cancels.</summary>
    public static void Show(FrameworkElement at, FrameworkElement content, string action, Func<bool> valid, Action done, Action<Open>? setUp = null)
    {
        var accept = new Button { Content = action, HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        var cancel = new Button { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(accept, "AskAccept");
        AutomationProperties.SetAutomationId(cancel, "AskCancel");
        var row = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(), new() }, Children = { accept, cancel } };
        Grid.SetColumn(cancel, 1);
        var flyout = new Flyout { Content = new StackPanel { Width = 280, Spacing = 12, Children = { content, row } }, Placement = FlyoutPlacementMode.Bottom };
        void Accept() { if (!valid()) return; flyout.Hide(); done(); }
        accept.Click += (_, _) => Accept();
        cancel.Click += (_, _) => flyout.Hide();
        content.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Accept(); } };
        setUp?.Invoke(new(flyout, accept, cancel));
        // A menu item asks: the menu closes first, or it would take this flyout down with it.
        at.DispatcherQueue.Post(() =>
        {
            if (at.XamlRoot is null) return;
            // A large picker is a window of its own over the app window, and a question from it must not come under it.
            flyout.ShouldConstrainToRootBounds = VisualTreeHelper.GetOpenPopupsForXamlRoot(at.XamlRoot).All(p => p.ShouldConstrainToRootBounds);
            flyout.ShowAt(at);
        });
    }

    static bool _picking;

    /// <summary>
    /// Opens one Windows picker. A second click while it opens, or is open, answers with none: Windows would keep each picker in a line
    /// and show the next one after the user cancels the first.
    /// </summary>
    static async Task<T> PickAsync<T>(T none, Func<Task<T>> pick)
    {
        if (_picking) return none;
        _picking = true;
        try { return await pick(); }
        finally { _picking = false; }
    }

    /// <summary>The Windows folder picker. Returns the path; null when the user cancels.</summary>
    public static Task<string?> FolderAsync(FrameworkElement from, PickerLocationId start) => PickAsync<string?>(null, async () =>
        (await new FolderPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = start, CommitButtonText = "Use this folder" }.PickSingleFolderAsync())?.Path);

    /// <summary>The Windows file picker for media files. Returns their paths; none when the user cancels.</summary>
    public static Task<IReadOnlyList<string>> MediaFilesAsync(FrameworkElement from, bool many, bool? audio = null) => PickAsync<IReadOnlyList<string>>([], async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId)
        {
            SuggestedStartLocation = audio == true ? PickerLocationId.MusicLibrary : PickerLocationId.VideosLibrary,
            CommitButtonText = many ? "Import" : "Use this file",
        };
        foreach (var (extension, type) in MediaStore.Types)
            if (audio is null || audio == (type == MediaType.Audio)) picker.FileTypeFilter.Add(extension);
        if (many) return (await picker.PickMultipleFilesAsync()).Select(f => f.Path).ToList();
        return await picker.PickSingleFileAsync() is { } one ? new[] { one.Path } : Array.Empty<string>();
    });

    /// <summary>The Windows file picker for one text file. Returns its path; null when the user cancels.</summary>
    public static Task<string?> TextFileAsync(FrameworkElement from) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, CommitButtonText = "Use this file" };
        picker.FileTypeChoices.Add("Text files", new List<string> { ".txt", ".text", ".md" });
        picker.FileTypeChoices.Add("PowerPoint files", PowerPointFile.Extensions.ToList());
        picker.FileTypeChoices.Add("All files", new List<string> { "*" });
        return (await picker.PickSingleFileAsync())?.Path;
    });

    /// <summary>The Windows file picker for one backup of a library. Returns its path; null when the user cancels.</summary>
    public static Task<string?> BackupAsync(FrameworkElement from) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.ComputerFolder, CommitButtonText = "Use this backup" };
        picker.FileTypeChoices.Add("Library backups", new List<string> { ".db" });
        return (await picker.PickSingleFileAsync())?.Path;
    });

    /// <summary>The Windows file picker for one package. Returns its path; null when the user cancels.</summary>
    public static Task<string?> PackageAsync(FrameworkElement from) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.Downloads, CommitButtonText = "Open" };
        picker.FileTypeChoices.Add("ChurchPresenter packages", new List<string> { Commands.Package.Extension });
        return (await picker.PickSingleFileAsync())?.Path;
    });

    /// <summary>The Windows file picker for one PowerPoint file. Returns its path; null when the user cancels.</summary>
    public static Task<string?> PowerPointAsync(FrameworkElement from) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, CommitButtonText = "Open" };
        picker.FileTypeChoices.Add("PowerPoint files", PowerPointFile.Extensions.ToList());
        return (await picker.PickSingleFileAsync())?.Path;
    });

    /// <summary>The Windows file picker for songs of ProPresenter. Returns their paths; none when the user cancels.</summary>
    public static Task<IReadOnlyList<string>> ProPresenterAsync(FrameworkElement from) => PickAsync<IReadOnlyList<string>>([], async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, CommitButtonText = "Open" };
        picker.FileTypeChoices.Add("ProPresenter files", new List<string> { ProPresenterFile.Extension });
        return (await picker.PickMultipleFilesAsync()).Select(f => f.Path).ToList();
    });

    /// <summary>The Windows file picker for one playlist file of ProPresenter. Returns its path; null when the user cancels.</summary>
    public static Task<string?> PlaylistAsync(FrameworkElement from) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, CommitButtonText = "Open" };
        picker.FileTypeChoices.Add("ProPresenter playlists", new List<string> { ProPresenterPlaylistFile.Extension });
        return (await picker.PickSingleFileAsync())?.Path;
    });

    /// <summary>The Windows file picker for what the library can take: a package or a PowerPoint file. Returns its path; null when the user cancels.</summary>
    public static Task<string?> ImportAsync(FrameworkElement from) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileOpenPicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.Downloads, CommitButtonText = "Open" };
        picker.FileTypeChoices.Add("Packages and PowerPoint files", PowerPointFile.Extensions.Prepend(Commands.Package.Extension).ToList());
        picker.FileTypeChoices.Add("ChurchPresenter packages", new List<string> { Commands.Package.Extension });
        picker.FileTypeChoices.Add("PowerPoint files", PowerPointFile.Extensions.ToList());
        return (await picker.PickSingleFileAsync())?.Path;
    });

    /// <summary>The Windows picker for a new package. Returns its path; null when the user cancels.</summary>
    public static Task<string?> SavePackageAsync(FrameworkElement from, string name) => PickAsync<string?>(null, async () =>
    {
        var picker = new FileSavePicker(from.XamlRoot.ContentIslandEnvironment.AppWindowId)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary, CommitButtonText = "Export", DefaultFileExtension = Commands.Package.Extension,
            SuggestedFileName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.'),
        };
        picker.FileTypeChoices.Add("ChurchPresenter package", new List<string> { Commands.Package.Extension });
        return (await picker.PickSaveFileAsync())?.Path is { } path ? path.EndsWith(Commands.Package.Extension, StringComparison.OrdinalIgnoreCase) ? path : path + Commands.Package.Extension : null;
    });

    /// <summary>Runs a library change and says why when the disk refuses it. The lists keep what is stored.</summary>
    public static void Try(string what, Action change)
    {
        try { change(); }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { LiveState.Current.Announce($"{what} did not work: {(e.InnerException ?? e).Message}"); }
    }

    /// <summary>Opens File Explorer with this file selected, or on this folder.</summary>
    public static void ShowInExplorer(string path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
}
