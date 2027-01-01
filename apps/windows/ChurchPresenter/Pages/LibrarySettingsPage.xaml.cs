using System.Globalization;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;

namespace ChurchPresenter.Pages;

/// <summary>One row in a list of the Library settings. Item is what its buttons act on.</summary>
public sealed record LibraryLine(string Name, string Detail, object Item)
{
    public string FirstName => Item switch { BinItem => $"Find the file of {Name}", string => $"Restore the backup of {Name}", _ => $"Restore {Name}" };
    public string OpenText => Item is Workspace { IsHere: false } ? "Find folder…" : "Open";
    public string OpenName => Item is Workspace { IsHere: false } ? $"Find the folder of {Name}" : $"Open {Name}";
    public string ForgetName => $"Remove {Name} from the list";
    public Visibility CanForget => Ui.Vis(Item is Workspace w && Workspaces.CanForget(w));
    public string SecondName => $"Delete {Name} permanently";
}

/// <summary>Settings › Library.</summary>
public sealed partial class LibrarySettingsPage : Page
{
    public LibrarySettingsPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Library);
        MediaBin.Changed += Fill;
        AppLibrary.StatusChanged += OnStatusChanged;
        LiveState.Current.PropertyChanged += OnLiveChanged;
        Workspaces.Changed += OnStatusChanged;
        LibraryFonts.Changed += ShowFonts;
        LiveState.Current.OutputChanged += ShowRestart;
        Fill();
        LibraryFonts.LookAsync().Watch(); // Somebody can have installed one just now.
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        MediaBin.Changed -= Fill;
        AppLibrary.StatusChanged -= OnStatusChanged;
        LiveState.Current.PropertyChanged -= OnLiveChanged;
        Workspaces.Changed -= OnStatusChanged;
        LibraryFonts.Changed -= ShowFonts;
        LiveState.Current.OutputChanged -= ShowRestart;
    }

    void OnLiveChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(LiveState.Scenario)) Fill(); }

    static string Kind(ContentKind k) => k switch
    {
        ContentKind.StageLayout => "Stage layout", ContentKind.LayerSet => "Layer set", ContentKind.ClearGroup => "Clear group",
        ContentKind.AudioPlaylist => "Audio playlist", ContentKind.Playlist => "Service", ContentKind.MediaCue => "Media", ContentKind.Input => "Video input", ContentKind.AudioInput => "Audio input", ContentKind.Capture => "Recording or stream", _ => k.ToString(),
    };

    internal static string Size(long bytes) => bytes <= 0 ? "0 KB" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1 << 20 ? $"{bytes / (double)(1 << 20):0.0} MB" : $"{Math.Max(1, bytes >> 10)} KB";
    internal static string When(DateTime local) =>
        (local.Date == DateTime.Today ? "today" : local.ToString(local.Year == DateTime.Today.Year ? "ddd, MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture)) + local.ToString("', 'h:mm tt", CultureInfo.CurrentCulture);

    void OnStatusChanged() => DispatcherQueue.Post(Fill);

    void Fill()
    {
        if (AppLibrary.IsReading) return; // StatusChanged follows when all of it is there.
        ShowWorkspaces();
        // The bar about a sample goes when the library is back.
        if (AppLibrary.IsOpen && Body.Visibility == Visibility.Collapsed) Result.IsOpen = false;
        Body.IsHitTestVisible = AppLibrary.IsOpen;
        Body.Visibility = Ui.Vis(AppLibrary.IsOpen);
        if (!AppLibrary.IsOpen)
        {
            Say(InfoBarSeverity.Informational, AppLibrary.Store is null ? "The library is not open" : "A design sample is open",
                AppLibrary.Store is null ? AppLibrary.Problem : "Choose “My library” under Settings › App › Demo data to see your library here.");
            return;
        }
        var store = AppLibrary.Store!;
        MeasureAsync(store.Paths).Watch();

        Set(MissingCard, MediaBin.Items.Where(i => i.IsMissing).Select(i => new LibraryLine(i.Name, i.Folder.Length > 0 ? $"{(i.IsAudio ? "Audio" : "Media")} · {i.Folder}" : i.IsAudio ? "Audio" : "Media", i)), "Every media file is in the library.");
        FindInButton.Visibility = Ui.Vis(MediaBin.Items.Any(i => i.IsMissing));
        LookForUnknownAsync(AppLibrary.Media!).Watch();
        ShowFonts();

        var deleted = AppLibrary.RecentlyDeleted();
        Set(DeletedCard, deleted.Select(d => new LibraryLine(d.Name, string.Join(" · ", new[] { Kind(d.Kind), $"deleted {When(d.At.ToLocalTime())}", d.UsedBy > 0 ? $"used in {(d.UsedBy == 1 ? "1 item" : $"{d.UsedBy} items")}" : "" }.Where(x => x.Length > 0)), d)),
            $"Nothing was deleted in the last {AppLibrary.KeepDeleted.Days} days.", $"After {AppLibrary.KeepDeleted.Days} days, an item goes for good unless something still uses it.");
        EmptyButton.IsEnabled = deleted.Count > 0;

        Set(BackupCard, store.Backups().Select(b => new LibraryLine(char.ToUpper(When(b.Time)[0], CultureInfo.CurrentCulture) + When(b.Time)[1..], Size(new FileInfo(b.File).Length) + (b.File.Contains("before", StringComparison.Ordinal) ? $" · made {Path.GetFileNameWithoutExtension(b.File)[(Path.GetFileNameWithoutExtension(b.File).IndexOf("before", StringComparison.Ordinal))..]}" : ""), b.File)),
            "No backup yet.", "One each day, for the last 10 days. A backup has all content but not the media files, which stay in the library folder.", "backup");

        ShowSecond();

        var bad = AppLibrary.Unreadable;
        UnreadableBlock.Visibility = Ui.Vis(bad.Count > 0);
        Set(UnreadableCard, bad.Select(u => new LibraryLine(u.Name, $"{Kind(u.Kind)} · {u.Problem}", u)), "", "They stay in the library as they are. A newer version of the app, or a backup, may be able to read them.");
    }

    void ShowFonts()
    {
        if (!AppLibrary.IsOpen) return;
        Set(FontsCard, LibraryFonts.All.OrderByDescending(f => f.Place is FontPlace.Stored or FontPlace.Missing).Select(f => new LibraryLine(f.Family, About(f), f)), "The content uses only the fonts of the Windows interface.",
            "The library keeps a copy of those that may be copied, for another PC.", "font");
        InstallFontsButton.Visibility = Ui.Vis(LibraryFonts.Gone.Any(f => f.Place == FontPlace.Stored));
        ShowRestart();
    }

    void ShowRestart()
    {
        RestartButton.Visibility = Ui.Vis(LibraryFonts.Waiting.Count > 0);
        RestartButton.IsEnabled = MainWindow.CanRestart;
    }

    static string About(LibraryFont f)
    {
        var copy = f.Files.Count == 0 ? "" : $"Copy in the library: {(f.Files.Count == 1 ? "1 file" : $"{f.Files.Count} files")}, {Size(f.Bytes)}";
        return f.Place switch
        {
            FontPlace.Stored => $"Not on this PC · {copy}",
            FontPlace.Missing => "Not on this PC, and the library has no copy. Install it yourself, or choose another font.",
            FontPlace.Waits => "Installed. ChurchPresenter shows it after its next start.",
            _ => copy.Length > 0 ? copy : $"No copy in the library: {LibraryFonts.WhyNoCopy(f)}",
        };
    }

    void OnInstallFonts(object sender, RoutedEventArgs e) => FontDialog.ShowAsync(XamlRoot, LibraryFonts.Gone).Watch();
    void OnRestart(object sender, RoutedEventArgs e) => MainWindow.Current?.RestartAsync().Watch();

    void ShowWorkspaces()
    {
        var now = AppLibrary.Workspace;
        LocationCard.Header = now?.Name ?? "Library folder";
        LocationCard.Description = now is { IsDemo: true } ? $"{AppLibrary.Folder}\nDemo workspace, with samples" : AppLibrary.Folder;
        RenameButton.Visibility = Ui.Vis(now is { IsHere: true });
        FolderButton.Visibility = Ui.Vis(Directory.Exists(AppLibrary.Folder));
        // A window that was started for one folder stays there.
        WorkspacesCard.Visibility = Ui.Vis(now is not null);
        if (now is null) return;
        var others = Workspaces.All().Where(w => !Workspaces.Same(w.Folder, now.Folder)).Select(w => new LibraryLine(w.Name, $"{(!w.IsHere ? "Not found · " : w.IsDemo ? "Demo · " : "")}{w.Folder}", w)).ToList();
        // A list that fills again closes its menus and loses the focus, so only when it is another one.
        if (WorkspacesCard.ItemsSource is not List<LibraryLine> shown || !shown.SequenceEqual(others)) WorkspacesCard.ItemsSource = others;
        WorkspacesCard.Description = others.Count == 0 ? "Each workspace has its own songs, services, themes, and media. Make one to train or to try things, and nothing of it gets into this one." : string.Join(", ", others.Take(4).Select(w => w.Name)) + (others.Count > 4 ? $" and {others.Count - 4} more" : "");
        if (others.Count == 0) WorkspacesCard.IsExpanded = false;
    }

    void OnRename(object sender, RoutedEventArgs e) => MainWindow.Current?.RenameWorkspaceAsync().Watch();
    void OnNewWorkspace(object sender, RoutedEventArgs e) => MainWindow.Current?.NewWorkspaceAsync().Watch();
    void OnAddWorkspace(object sender, RoutedEventArgs e) => MainWindow.Current?.AddWorkspaceAsync().Watch();
    void OnOpenWorkspace(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LibraryLine { Item: Workspace w } }) MainWindow.Current?.SwitchToAsync(w).Watch();
    }
    void OnForgetWorkspace(object sender, RoutedEventArgs e) { if (sender is Button { Tag: LibraryLine { Item: Workspace w } }) Ask.Try("Remove from the list", () => Workspaces.Forget(w)); }

    /// <summary>Looks at each file in the folder, so not on the thread of the window.</summary>
    async Task LookForUnknownAsync(MediaStore media)
    {
        IReadOnlyList<string> unknown;
        try { unknown = await Task.Run(media.Unknown); }
        // The library closed meanwhile, or the disk is gone. Another line of this page says so.
        catch (Exception e) when (AppLibrary.IsDiskError(e) || e is ObjectDisposedException or InvalidOperationException) { return; }
        if (AppLibrary.Media != media) return;
        Set(UnknownCard, unknown.Select(f => new LibraryLine(Path.GetFileName(f), Path.GetDirectoryName(f)!, new object())), "None. ChurchPresenter does not move or delete a file that it did not put there.");
        AdoptButton.IsEnabled = unknown.Count > 0;
    }

    /// <summary>Fills an expander, and says in its header line how many rows it has.</summary>
    static void Set(CommunityToolkit.WinUI.Controls.SettingsExpander card, IEnumerable<LibraryLine> lines, string none, string note = "", string noun = "item")
    {
        var rows = lines.ToList();
        card.ItemsSource = rows;
        var count = rows.Count == 1 ? $"1 {noun}" : $"{rows.Count} {noun}s";
        card.Description = rows.Count == 0 ? none : note.Length > 0 ? $"{count}. {note}" : count;
        if (rows.Count == 0) card.IsExpanded = false;
    }

    async Task MeasureAsync(LibraryPaths paths)
    {
        static long Of(string folder) { try { return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0; } catch (IOException) { return 0; } }
        var (media, trash, content) = await Task.Run(() => (Of(Path.Combine(paths.Root, LibraryPaths.Media)), Of(Path.Combine(paths.Root, LibraryPaths.Trash)), new[] { paths.Database, paths.Database + "-wal" }.Where(File.Exists).Sum(f => new FileInfo(f).Length)));
        if (AppLibrary.Folder == paths.Root) LocationCard.Description = $"{paths.Root}\n{(AppLibrary.Workspace is { IsDemo: true } ? "Demo workspace · " : "")}{Size(media)} of media{(trash > 0 ? $" · {Size(trash)} in Trash" : "")} · {Size(content)} of other content";
    }

    void Say(InfoBarSeverity severity, string title, string message = "") => (Result.Severity, Result.Title, Result.Message, Result.IsOpen) = (severity, title, message, true);

    /// <summary>Runs a command, shows the lists again and says how it went.</summary>
    void Do(string done, string failed, Action act)
    {
        try { act(); Say(InfoBarSeverity.Success, done); }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { Say(InfoBarSeverity.Error, failed, (e.InnerException ?? e).Message); }
        Fill();
    }

    void OnExport(object sender, RoutedEventArgs e) => ExportDialog.ShowAsync(XamlRoot).Watch();
    void OnImport(object sender, RoutedEventArgs e) => ImportPage.PickAsync(this).Watch();

    void OnOpenFolder(object sender, RoutedEventArgs e) => Ask.ShowInExplorer(AppLibrary.Store!.Paths.Root);

    async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (AppLibrary.Media is not { } media || sender is not Button { IsEnabled: true } button) return;
        int found = 0;
        button.IsEnabled = false;
        try { found = await Task.Run(() => { int n = media.Find(); media.Organize(); return n; }); }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { Say(InfoBarSeverity.Error, "The check did not finish", (x.InnerException ?? x).Message); return; }
        finally { button.IsEnabled = true; }
        if (AppLibrary.Media != media || !AppLibrary.IsOpen) return;
        Result.Severity = InfoBarSeverity.Success;
        MediaBin.Reload();
        int missing = MediaBin.Items.Count(i => i.IsMissing);
        if (Result.Severity == InfoBarSeverity.Success)
            Say(missing > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success, missing > 0 ? missing == 1 ? "1 file is missing" : $"{missing} files are missing" : "Every media file is in the library",
                found > 0 ? $"{(found == 1 ? "1 file that was" : $"{found} files that were")} moved or renamed went back to {(found == 1 ? "its" : "their")} place." : "");
    }

    async void OnFindIn(object sender, RoutedEventArgs e)
    {
        if (!FindInButton.IsEnabled || await Ask.FolderAsync(this, PickerLocationId.ComputerFolder) is not { } folder) return;
        int before = MediaBin.Items.Count(i => i.IsMissing), found;
        FindInButton.IsEnabled = false;
        Say(InfoBarSeverity.Informational, "Looking for the missing files", $"In {folder}. A large disk takes some minutes.");
        var named = new List<NameMatch>();
        try
        {
            found = await MediaBin.FindInAsync(folder, named);
            if (named.Count > 0 && AppLibrary.IsOpen && await AskNamed(named) is { Count: > 0 } use)
            {
                var failed = await MediaBin.UseAsync(use);
                found += use.Count - failed.Count;
                if (failed.Count > 0) { Say(InfoBarSeverity.Error, failed.Count == 1 ? "1 file could not be used" : $"{failed.Count} files could not be used", string.Join("\n", failed)); Fill(); return; }
            }
        }
        // The library closed meanwhile, or the disk is gone.
        catch (Exception x) when (AppLibrary.IsDiskError(x) || x is ObjectDisposedException or InvalidOperationException) { Say(InfoBarSeverity.Error, "The search did not finish", (x.InnerException ?? x).Message); return; }
        finally { FindInButton.IsEnabled = true; }
        if (!AppLibrary.IsOpen) return;
        int left = MediaBin.Items.Count(i => i.IsMissing);
        Say(found == 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success, found == 0 ? "None of the missing files is in that folder" : before - left == 1 ? "1 media item has its file again" : $"{before - left} media items have their files again",
            left == 0 ? "" : $"{(left == 1 ? "1 is" : $"{left} are")} still missing. “Find file…” gives an item another file.");
        Fill();
    }

    /// <summary>
    /// Files with the right name and other content: a video that somebody exported again, or another video. Only a person knows, so each has a
    /// check box with its place, size and date. Returns the ones to use.
    /// </summary>
    async Task<List<NameMatch>> AskNamed(List<NameMatch> files)
    {
        var rows = files.Select(f =>
        {
            var text = new StackPanel { Children = { new TextBlock { Text = f.Name, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = $"{f.File}\n{Size(f.Bytes)} · changed {f.Changed.ToString("d", CultureInfo.CurrentCulture)}", TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["SecondaryCaptionTextStyle"] } } };
            var box = new CheckBox { IsChecked = true, Content = text, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(box, $"{f.Name}, {f.File}");
            return (File: f, Box: box);
        }).ToList();
        var list = new StackPanel { Spacing = 8 };
        foreach (var r in rows) list.Children.Add(r.Box);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = files.Count == 1 ? "Use this file?" : "Use these files?", PrimaryButtonText = "Use", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            Content = new StackPanel { Spacing = 12, Children = {
                new TextBlock { Text = $"{(files.Count == 1 ? "It has the name of a missing file" : "They have the names of missing files")}, but not the same content. It can be a newer version, or something else.", TextWrapping = TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = 320, Content = list } } },
        };
        return await dialog.AskAsync() == ContentDialogResult.Primary ? rows.Where(r => r.Box.IsChecked == true).Select(r => r.File).ToList() : [];
    }

    async void OnFindFile(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryLine { Item: BinItem i } }) return;
        try
        {
            if (await Ask.MediaFilesAsync(this, many: false, i.IsAudio) is not [var file]) return;
            await MediaBin.RelinkAsync(i, file);
            Say(InfoBarSeverity.Success, $"{i.Name} has its file again");
        }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { Say(InfoBarSeverity.Error, $"{i.Name} still has no file", x.Message); }
    }

    async void OnAdopt(object sender, RoutedEventArgs e)
    {
        AdoptButton.IsEnabled = false;
        IReadOnlyList<string> files;
        List<string> failed;
        try { failed = await MediaBin.AdoptAsync(files = AppLibrary.Media!.Unknown()); }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { Say(InfoBarSeverity.Error, "The files were not added", x.Message); AdoptButton.IsEnabled = true; return; }
        if (!AppLibrary.IsOpen) return;
        AppLibrary.RefreshStillsAsync().Watch();
        int added = files.Count - failed.Count;
        Say(failed.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success, added == 1 ? "Added 1 file to the bins" : $"Added {added} files to the bins", string.Join("\n", failed));
        Fill();
    }

    void OnRestoreItem(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LibraryLine { Item: AppLibrary.DeletedItem d } }) Do($"{d.Name} is back", $"{d.Name} did not come back", () => AppLibrary.RestoreDeleted(d));
    }

    void OnPurge(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LibraryLine { Item: AppLibrary.DeletedItem d } } b)
            Ask.Confirm(b, $"Delete “{d.Name}” permanently? You cannot undo this.{Note([d])}", "Delete permanently", () => Do($"{d.Name} is deleted", $"{d.Name} was not deleted", () => AppLibrary.Purge(new[] { d })));
    }

    void OnEmpty(object sender, RoutedEventArgs e)
    {
        var all = AppLibrary.RecentlyDeleted();
        Ask.Confirm(EmptyButton, $"Delete {(all.Count == 1 ? $"“{all[0].Name}”" : $"all {all.Count} items")} permanently? You cannot undo this.{Note(all)}", "Delete permanently", () => Do("The deleted items are gone", "The items were not deleted", () => AppLibrary.Purge(all)));
    }

    static string Note(List<AppLibrary.DeletedItem> items)
    {
        bool one = items.Count == 1;
        var note = "";
        if (items.Any(d => d.Kind == ContentKind.MediaCue)) note += one ? " Its media file goes too, unless another item plays it." : " Media files that no other item plays go too.";
        if (items.Any(d => d.Kind == ContentKind.Presentation && d.UsedBy > 0)) note += one ? " The services that use it keep it." : " Services keep the presentations that they use.";
        return note;
    }

    void OnBackUp(object sender, RoutedEventArgs e) => Do("The library is backed up", "No backup was made", () =>
    {
        AppLibrary.BackUpNow();
    });

    async void OnRestoreFile(object sender, RoutedEventArgs e)
    {
        if (await Ask.BackupAsync(this) is not { } file || !AppLibrary.IsOpen) return;
        Ask.Confirm(RestoreFileButton, $"Go back to the library in “{Path.GetFileName(file)}”? The library of now is backed up first. Screens go blank.", "Restore", () => Do("This is the library of that file", "The backup was not restored", () => AppLibrary.Restore(file)));
    }

    void ShowSecond()
    {
        bool on = AppLibrary.BackupFolder.Length > 0;
        SecondCard.Description = on ? $"{AppLibrary.BackupFolder}\nEach backup goes there too. Media files are not in it."
            : "A copy of each backup on another disk, a USB drive, or a network folder. The library stays safe when the disk of this PC fails.";
        SecondStop.Visibility = Ui.Vis(on);
    }

    async void OnSecondFolder(object sender, RoutedEventArgs e)
    {
        if (await Ask.FolderAsync(this, PickerLocationId.ComputerFolder) is not { } folder || AppLibrary.Store is not { } store) return;
        // A folder that Windows does not let the app write to must show now, not at the next backup.
        try { await Task.Run(() => { if (store.Backups().Count == 0) store.Backup(); store.CopyBackup(folder); }); }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { Say(InfoBarSeverity.Error, "That folder cannot have the backups", (x.InnerException ?? x).Message); return; }
        if (AppLibrary.Store != store) return;
        AppLibrary.SetBackupFolder(folder);
        ShowSecond();
        Say(InfoBarSeverity.Success, "The backups go to a second folder", folder);
    }

    void OnSecondStop(object sender, RoutedEventArgs e)
    {
        AppLibrary.SetBackupFolder("");
        ShowSecond();
        Say(InfoBarSeverity.Informational, "The backups stay in the library folder", "The copies that are in the second folder stay there.");
    }

    void OnRestoreBackup(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LibraryLine { Item: string file } line } b)
            Ask.Confirm(b, $"Go back to the library of {line.Name}? The library of now is backed up first. Screens go blank.", "Restore", () => Do($"This is the library of {line.Name}", "The backup was not restored", () => AppLibrary.Restore(file)));
    }
}
