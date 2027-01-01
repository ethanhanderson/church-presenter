using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Pages.Edit;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls;

/// <summary>Every kind of content the library lists. The tree shows one kind, one folder of it, or all of them.</summary>
public enum LibraryKind { Song, Scripture, Presentation, Media, Audio, Theme, Prop, StageLayout }

/// <summary>Which page opened the library. It decides the main action: Show adds to the service, Edit opens the item.</summary>
public enum LibraryHost { Show, Edit }

/// <summary>One line of the library. Target is the object itself: a LibraryEntry, SourceCatalog.Entry, Theme, PropItem or StageLayout.</summary>
public sealed class LibraryRow : Observable
{
    string _detail = "";
    public string Title { get; init; } = "";
    public LibraryKind Kind { get; init; }
    public string Folder { get; private set; } = "";
    public string Detail { get => _detail; init => _detail = value; }
    public string Length { get; init; } = "";
    public bool Missing { get; init; }
    public object Target { get; private set; } = null!;
    /// <summary>The media or audio item of a file row; null for the other kinds.</summary>
    public BinItem? Bin { get; init; }
    /// <summary>The versions of a song that has more than one, as the tags of the row. The one that is on is the Target.</summary>
    public IReadOnlyList<VersionTag> Versions { get; private set; } = [];

    public LibraryRow(object target, string folder = "") => (Target, Folder) = (target, folder);

    /// <summary>The same row with the line of a slide that the search found in place of the detail.</summary>
    public LibraryRow With(string line) => new(Target, Folder) { Title = Title, Kind = Kind, Length = Length, Missing = Missing, Bin = Bin, Detail = Folder.Length > 0 ? $"{Folder} · “{line}”" : $"“{line}”" };

    /// <summary>The row of a whole song. Its tags take the place of the folder in the detail. A song with one version is the same row.</summary>
    public LibraryRow AsSong(string line)
    {
        if (Target is not LibraryEntry { Song: not null } e || SongVersions.Of(e) is not { Count: > 1 } all) return line.Length > 0 ? With(line) : this;
        var row = new LibraryRow(e, Folder) { Title = Title, Kind = Kind, Detail = line.Length > 0 ? $"“{line}”" : e.Detail };
        row.Versions = all.Select(v => new VersionTag(v, SongVersions.Label(v)) { IsOn = v == e }).ToList();
        return row;
    }

    /// <summary>Another version is the one that the commands work on. Requires: it is in Versions.</summary>
    public void Pick(LibraryEntry version)
    {
        foreach (var v in Versions) v.IsOn = v.Entry == version;
        (Target, Folder, _detail) = (version, version.Folder, version.Detail);
        Raise(nameof(Detail));
        Raise(nameof(SpokenName));
    }
    /// <summary>The same item keeps this across a refresh, also when its name changes.</summary>
    public object Key => Target switch { LibraryEntry e => e.Id, IContent c => c.Id, SourceCatalog.Entry s => Bin?.Id ?? (object)s.Name, _ => Target };

    public string Glyph => Kind switch
    {
        LibraryKind.Song => Glyphs.Song,
        LibraryKind.Scripture => Glyphs.Scripture,
        LibraryKind.Presentation => Target is LibraryEntry { Kind: ItemKind.Cue } ? ServiceItem.IconOf(ItemKind.Cue) : Glyphs.Presentation,
        LibraryKind.Media => "\uE714",
        LibraryKind.Audio => "\uE8D6",
        LibraryKind.Theme => Glyphs.Theme,
        LibraryKind.Prop => Glyphs.Prop,
        _ => Glyphs.Stage,
    };
    public string KindName => Kind switch
    {
        LibraryKind.StageLayout => "Stage layout",
        LibraryKind.Presentation => Target is LibraryEntry e ? e.KindName : "Presentation",
        _ => Kind.ToString(),
    };
    public Visibility TagsVisibility => Versions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MissingVisibility => Missing ? Visibility.Visible : Visibility.Collapsed;
    public string SpokenName => string.Join(", ", new[] { Title, Versions.FirstOrDefault(v => v.IsOn) is { } on ? $"{Versions.Count} versions, {on.Label} is chosen" : "", KindName, Length, Missing ? "file missing" : "" }.Where(t => t.Length > 0));
    /// <summary>Items that can join a service as their own item: songs, scripture and presentations.</summary>
    public bool CanAdd => Target is LibraryEntry;
    /// <summary>Everything but media and audio files opens in an editor. A shader is a media item without a file.</summary>
    public bool CanEdit => Bin?.Shader is not null || Kind is not (LibraryKind.Media or LibraryKind.Audio);
    public bool CanPlay => Kind is LibraryKind.Media or LibraryKind.Audio;

    /// <summary>The whole library, read fresh, so items made in the Edit page or added to the service show at once.</summary>
    public static List<LibraryRow> All()
    {
        var rows = new List<LibraryRow>();
        foreach (var e in Library.All)
            rows.Add(new(e, e.Folder)
            {
                Title = e.Title,
                Kind = e.Kind switch { ItemKind.Song => LibraryKind.Song, ItemKind.Scripture => LibraryKind.Scripture, _ => LibraryKind.Presentation },
                // A song's arrangements stay in view: the operator checks them before the service.
                Detail = e.Kind == ItemKind.Song ? e.Folder.Length > 0 ? $"{e.Folder} · {e.Detail}" : e.Detail : e.Kind == ItemKind.Cue ? e.KindName : $"{e.KindName} · {e.SlidesText}",
            });
        var bin = MediaBin.Items.DistinctBy(i => i.Name).ToDictionary(i => i.Name);
        foreach (var s in SourceCatalog.All)
            rows.Add(new(s, s.Folder)
            {
                Title = s.Name, Bin = bin.GetValueOrDefault(s.Name), Missing = s.Missing, Length = s.Length,
                Kind = s.Layer == "audio" ? LibraryKind.Audio : LibraryKind.Media,
                Detail = s.Detail.Length > 0 ? s.Detail : s.Folder,
            });
        foreach (var t in ThemeCatalog.All)
            rows.Add(new(t) { Title = t.Name, Kind = LibraryKind.Theme, Detail = (t.Slides.Count == 1 ? "Theme · 1 slide" : $"Theme · {t.Slides.Count} slides") + (t.ForNew ? " · for new presentations" : "") });
        foreach (var p in PropCatalog.All)
            rows.Add(new(p) { Title = p.Name, Kind = LibraryKind.Prop, Detail = p.Meta });
        foreach (var l in StageLayout.All)
            rows.Add(new(l) { Title = l.Name, Kind = LibraryKind.StageLayout, Detail = l.Detail });
        return rows;
    }
}

/// <summary>A version of a song in the library: a tag in the row of the song, and a line in its details.</summary>
public sealed class VersionTag(LibraryEntry entry, string label) : Observable
{
    bool _on;
    public LibraryEntry Entry => entry;
    public string Label => label;
    public string Detail => entry.Detail;
    /// <summary>The version that the row adds and opens.</summary>
    public bool IsOn { get => _on; set => Set(ref _on, value); }
    public override string ToString() => $"{label}, {Detail}";
}

/// <summary>
/// A node in the library tree: a filter over the rows. Key finds the node again after the tree is rebuilt. Folder is set for a
/// folder that the user can rename and delete, and Holds is the kind of folder that "New folder" makes here.
/// </summary>
public sealed record LibraryNode(string Key, string Label, Func<LibraryRow, bool> Match, StoredFolder? Folder = null, FolderKind Holds = FolderKind.Presentations)
{
    public override string ToString() => Label;
}

/// <summary>
/// The full library for the Show and Edit pages. Requires: <see cref="Host"/> set before the control loads. Ensures: Add puts a
/// library entry at the end of the open service, Edit opens the item in the Edit page, Play cues a media or audio file live.
/// </summary>
public sealed partial class LibraryBrowser : UserControl
{
    List<LibraryRow> _all = [];
    LibraryNode _node = null!;
    /// <summary>The folder of songs that was open last. The songs of one service often come from one folder.</summary>
    static string _last = "";
    /// <summary>The folder of the last visit is one of another library now.</summary>
    internal static void ForgetFolder() => _last = "";
    TreeViewNode _servicesNode = null!;
    /// <summary>The keys of the nodes that are open, so a rebuilt tree looks the same.</summary>
    readonly HashSet<string> _open = ["folders"];
    /// <summary>The key of the row to select after the next refresh, for a copy that a command made.</summary>
    internal object? _select;
    /// <summary>The cue to edit when the library is closed. Two dialogs cannot be open at once.</summary>
    internal ServiceItem? _editNext;
    Deleted? _lastDelete;
    bool _queued, _refreshing;

    /// <summary>Raised when the item opened in the Edit page, so a dialog that hosts this control can close.</summary>
    public event Action? Opened;

    public LibraryHost Host { get; set; } = LibraryHost.Show;

    public LibraryBrowser()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _lastDelete = Trash.Latest;
            Library.Changed += QueueRefresh;
            MediaBin.Changed += QueueRefresh;
            Trash.Changed += OnTrashChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            Library.Changed -= QueueRefresh;
            MediaBin.Changed -= QueueRefresh;
            Trash.Changed -= OnTrashChanged;
        };
    }

    /// <summary>One command can raise several changes; the list is read once after all of them.</summary>
    void QueueRefresh()
    {
        if (_queued) return;
        _queued = true;
        DispatcherQueue.TryEnqueue(() => { _queued = false; if (IsLoaded) Refresh(); });
    }

    /// <summary>Reads the library again and keeps the folder and the filter, so the list shows what changed.</summary>
    public void Refresh()
    {
        AppLibrary.ReadCurrentPlan(); // "Used in" counts what is in the open service now.
        _all = LibraryRow.All();
        BuildTree();
        // Play is a live action, so only the Show page offers it; the main action is the accent button.
        AddButton.Style = (Style)Application.Current.Resources[Host == LibraryHost.Show ? "AccentButtonStyle" : "DefaultButtonStyle"];
        EditButton.Style = (Style)Application.Current.Resources[Host == LibraryHost.Edit ? "AccentButtonStyle" : "DefaultButtonStyle"];
        AddButton.Content = $"Add to {OpenService}";
        _refreshing = true;
        Show(_node);
        _refreshing = false;
    }

    /// <summary>Opens the Services folder, as the Show page's service picker asks for it.</summary>
    public void ShowServices()
    {
        if (Folders.RootNodes.Count == 0) { _all = LibraryRow.All(); BuildTree(); }
        _servicesNode.IsExpanded = true;
        Folders.SelectedNode = _servicesNode;
        Show((LibraryNode)_servicesNode.Content);
    }

    TreeViewNode N(string key, string label, Func<LibraryRow, bool> match, StoredFolder? folder = null, FolderKind holds = FolderKind.Presentations) =>
        new() { Content = new LibraryNode(key, label, match, folder, holds), IsExpanded = _open.Contains(key) };

    /// <summary>Builds the tree from what the library has now. The open nodes stay open, and the node that is shown stays shown.</summary>
    void BuildTree()
    {
        foreach (var n in Folders.RootNodes)
            if (n.Content is LibraryNode l) { if (n.IsExpanded) _open.Add(l.Key); else _open.Remove(l.Key); }
        Folders.RootNodes.Clear();

        TreeViewNode WithFolders(TreeViewNode parent, FolderKind kind, Func<LibraryRow, bool> isKind)
        {
            foreach (var f in Library.FoldersOf(kind)) parent.Children.Add(N($"folder:{f.Id}", f.Name, r => isKind(r) && r.Folder == f.Name, f, kind));
            return parent;
        }
        // A folder holds songs, scripture and presentations together, so the folders have a node of their own, also the empty ones.
        // A service lists the library items that it uses.
        static HashSet<Guid> Of(IEnumerable<ServicePlan> plans) => plans.SelectMany(p => p.Sections).SelectMany(s => s.Items).Select(i => i.Presentation).ToHashSet();
        var used = Of(Plans.All.Where(p => !p.IsTemplate && p.Date >= DateTime.Today));
        _servicesNode = N("services", "Services", r => r.Target is LibraryEntry e && used.Contains(e.Id));
        foreach (var p in Plans.All.Where(p => !p.IsTemplate && (p.Date >= Plans.Today || p.IsCurrent)).OrderBy(p => p.Date))
        {
            var its = new Lazy<HashSet<Guid>>(() => Of(new[] { p }));
            _servicesNode.Children.Add(N($"service:{p.Id}", p.ShortName, r => r.Target is LibraryEntry e && its.Value.Contains(e.Id)));
        }
        var all = N("all", "All content", _ => true);
        foreach (var n in new[]
        {
            all, N("songs", "Songs", r => r.Kind == LibraryKind.Song), N("scripture", "Scripture", r => r.Kind == LibraryKind.Scripture),
            N("presentations", "Presentations", r => r.Kind == LibraryKind.Presentation),
            WithFolders(N("folders", "Folders", r => r.Target is LibraryEntry && r.Folder.Length > 0), FolderKind.Presentations, r => r.Target is LibraryEntry),
            WithFolders(N("media", "Media", r => r.Kind == LibraryKind.Media, holds: FolderKind.Media), FolderKind.Media, r => r.Kind == LibraryKind.Media),
            WithFolders(N("audio", "Audio", r => r.Kind == LibraryKind.Audio, holds: FolderKind.Audio), FolderKind.Audio, r => r.Kind == LibraryKind.Audio),
            N("themes", "Themes", r => r.Kind == LibraryKind.Theme), N("props", "Props", r => r.Kind == LibraryKind.Prop),
            N("stage", "Stage layouts", r => r.Kind == LibraryKind.StageLayout), _servicesNode,
        }) Folders.RootNodes.Add(n);

        var key = _node?.Key ?? (_select is null ? _last : "");
        var shown = Folders.RootNodes.SelectMany(n => n.Children.Prepend(n)).FirstOrDefault(n => ((LibraryNode)n.Content).Key == key) ?? all;
        Folders.SelectedNode = shown;
        _node = (LibraryNode)shown.Content;
    }

    /// <summary>The service the Show page picker has open, by the name the picker shows.</summary>
    static string OpenService => Plans.Current.Name;

    /// <summary>The services that use an entry: the planned ones, and the open service once the entry is added to it.</summary>
    static List<string> UsedIn(LibraryRow r)
    {
        if (r.Target is not LibraryEntry e) return [];
        return [.. e.UsedIn];
    }

    void OnFolderInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeViewNode { Content: LibraryNode n }) Show(n);
    }

    // With other words, the best match is meant, and not the row that was chosen before.
    void OnFilterChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Show(_node, first: args.Reason == AutoSuggestionBoxTextChangeReason.UserInput && Filter.Text.Trim().Length > 0);

    void Show(LibraryNode n, bool first = false)
    {
        _node = n;
        _last = n.Key == "songs" || n.Folder?.Kind == FolderKind.Presentations ? n.Key : "";
        var q = Filter.Text.Trim();
        var keep = _select ?? (Rows.SelectedItem as LibraryRow)?.Key;
        int at = Rows.SelectedIndex;
        _select = null;
        var found = q.Length == 0 ? _all.Select(r => (Row: r, Rank: 0, Line: "")).ToList() : Found(q);
        var match = found.Where(x => n.Match(x.Row)).ToList();
        // A song has one row, whatever versions of it match. The list of a service shows what is in it, so there each version is a row.
        var rows = (n.Key.StartsWith("service", StringComparison.Ordinal) ? match : SongVersions.OnePerSong(match, x => x.Row.Target as LibraryEntry, x => x.Rank)).Select(x => x.Row.AsSong(x.Line)).ToList();
        // A command keeps the version that it was about, and another folder shows its own version.
        if (!first && keep is Guid id && !rows.Exists(r => id.Equals(r.Key)) && rows.Find(r => r.Versions.Any(v => v.Entry.Id == id)) is { } its && (_refreshing || match.Exists(x => id.Equals(x.Row.Key))))
            its.Pick(its.Versions.First(v => v.Entry.Id == id).Entry);
        Rows.ItemsSource = rows;
        // A person who forgot that a folder is open would think that the song is not in the library.
        ElsewhereButton.Visibility = Vis(rows.Count == 0 && found.Count > 0);
        int others = rows.Count > 0 ? 0 : SongVersions.OnePerSong(found, x => x.Row.Target as LibraryEntry, x => x.Rank).Count;
        ElsewhereButton.Content = others == 1 ? "Show 1 result in all content" : $"Show {others} results in all content";
        Empty.Text = q.Length > 0 ? "Nothing matches the filter" : n.Folder is not null ? "This folder is empty" : "Nothing here yet";
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Details.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (rows.Count == 0) return;
        // After a delete the row that takes its place is selected; in another folder it is the first row.
        Rows.SelectedItem = (first ? null : rows.FirstOrDefault(r => r.Key.Equals(keep))) ?? rows[_refreshing ? Math.Clamp(at, 0, rows.Count - 1) : 0];
        Rows.ScrollIntoView(Rows.SelectedItem);
    }

    /// <summary>The rows for these words, the best first. A presentation is found by the words on its slides too.</summary>
    List<(LibraryRow Row, int Rank, string Line)> Found(string q)
    {
        var hits = LibrarySearch.Find(q).ToDictionary(h => h.Entry);
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        (LibraryRow Row, int Rank, string Line)? Match(LibraryRow r)
        {
            if (r.Target is LibraryEntry e) return hits.TryGetValue(e, out var hit) ? (r, hit.Rank, hit.Line) : null;
            return !words.All(w => r.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || r.Detail.Contains(w, StringComparison.CurrentCultureIgnoreCase)) ? null
                : (r, r.Title.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 2, "");
        }
        return _all.Select(Match).OfType<(LibraryRow Row, int Rank, string Line)>().OrderBy(x => x.Rank).ToList();
    }

    void OnElsewhere(object sender, RoutedEventArgs e)
    {
        Folders.SelectedNode = Folders.RootNodes[0];
        Show((LibraryNode)Folders.RootNodes[0].Content, first: true);
        FocusFilter();
    }

    LibraryRow? Selected => Rows.SelectedItem as LibraryRow;

    void OnRowChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is not { } r) return;
        if (!_refreshing) DoneBar.IsOpen = false;
        _filling = true;
        VersionList.ItemsSource = r.Versions;
        VersionList.SelectedItem = r.Versions.FirstOrDefault(v => v.IsOn);
        _filling = false;
        VersionsBlock.Visibility = Vis(r.Versions.Count > 0);
        ShowDetails(r);
    }

    bool _filling;

    /// <summary>The list of versions decides what the preview, the words and the buttons are about.</summary>
    void OnVersionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Selected is not { } r || VersionList.SelectedItem is not VersionTag v) return;
        r.Pick(v.Entry);
        ShowDetails(r);
    }

    /// <summary>A click on a tag chooses that version. The list in the details does the same for the keyboard.</summary>
    void OnTagTapped(object sender, TappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VersionTag tag }) return;
        if (Rows.Items.OfType<LibraryRow>().FirstOrDefault(r => r.Versions.Contains(tag)) is not { } row) return;
        Rows.SelectedItem = row;
        VersionList.SelectedItem = tag;
    }

    void OnVersionDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) { if (Selected is { } r) Main(r); }

    void ShowDetails(LibraryRow r)
    {
        DetailTitle.Text = r.Title;
        DetailKind.Text = r.Folder.Length > 0 ? $"{r.KindName} · {r.Folder}" : r.KindName;
        MissingBar.IsOpen = r.Missing;
        Preview(r);
        var (content, theme, used) = Describe(r);
        DetailContent.Text = content;
        DetailTheme.Text = theme;
        DetailUsedIn.Text = used;
        ContentBlock.Visibility = Vis(content.Length > 0);
        ThemeBlock.Visibility = Vis(theme.Length > 0);
        UsedBlock.Visibility = Vis(used.Length > 0);
        var entry = r.Target as LibraryEntry;
        DetailSong.Text = entry?.Summary.Info?.Text ?? "";
        SongBlock.Visibility = Vis(DetailSong.Text.Length > 0);
        // Two songs with one title often differ only in the words, so they are here to read before the song goes in a service.
        DetailWords.Text = string.Join("\n\n", (entry?.Summary.Words ?? []).Take(60));
        WordsBlock.Visibility = Vis(DetailWords.Text.Length > 0);
        AddButton.Visibility = Vis(r.CanAdd);
        EditButton.Visibility = Vis(r.CanEdit);
        PlayButton.Visibility = Vis(r.CanPlay && Host == LibraryHost.Show);
        PlayButton.IsEnabled = !r.Missing;
    }

    static Visibility Vis(bool v) => v ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The detail lines: what the item holds, its theme, and where it is used.</summary>
    static (string Content, string Theme, string Used) Describe(LibraryRow r) => r.Target switch
    {
        LibraryEntry e => (
            e.Kind == ItemKind.Song ? $"{e.SlidesText} · groups {e.Groups} · {e.Arrangements} arrangement{(e.Arrangements == 1 ? "" : "s")}" : e.Kind == ItemKind.Cue ? string.Join(", ", Library.Look(e).CueSteps.Select(s => s.Summary)) : e.SlidesText,
            e.ThemeText,
            (UsedIn(r) is { Count: > 0 } u ? Some(u) : "Not in a service") + (e.Modified.Length > 0 ? $"\nChanged {e.Modified}" : "")),
        SourceCatalog.Entry s => (string.Join(" · ", new[] { s.Detail, s.Length }.Where(x => x.Length > 0)), "", ""),
        Theme t => (string.Join(", ", t.Slides.Select(x => x.Name)), "",
            Library.All.Where(e => ThemeCatalog.ThemeOf(e.Theme) == t).Select(e => e.Title).ToList() is { Count: > 0 } users
                ? Some(users) : "No library item uses it"),
        PropItem p => (p.Meta, "", ""),
        StageLayout l => (string.Join(", ", l.Objects.Select(x => x.Name)), "",
            string.Join(", ", LiveState.Current.ScreensIn(ScreenGroup.Stage).Where(sc => sc.Look == l.Name).Select(sc => sc.Name)) is { Length: > 0 } screens ? screens : "No stage screen uses it"),
        _ => ("", "", ""),
    };

    /// <summary>The first names of a list that can have thousands.</summary>
    static string Some(IReadOnlyList<string> names) => names.Count <= 14 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(12))}, and {names.Count - 12} more";

    /// <summary>A first look at the item: the first slide of a presentation, or a stage layout. Media and props show no preview.</summary>
    void Preview(LibraryRow r)
    {
        object? first = r.Target switch { LibraryEntry e => Library.Look(e).Slides.FirstOrDefault(), StageLayout l => l, _ => null };
        PreviewCard.Visibility = Vis(first is not null);
        PreviewImage.Item = first;
    }

    void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (Selected is { } r) Main(r);
    }

    void OnAdd(object sender, RoutedEventArgs e) { if (Selected is { } r && !Ui.IsTwice(sender)) Add(r); }
    void OnEdit(object sender, RoutedEventArgs e) { if (Selected is { } r) Edit(r); }

    void OnPlay(object sender, RoutedEventArgs e) { if (Selected is { } r) Play(r); }

    void Play(LibraryRow r)
    {
        if (r.Target is not SourceCatalog.Entry s) return;
        LiveState.Current.Cue(s.Layer, s.Cue);
        Done($"Playing {s.Name}", "");
    }

    /// <summary>Adds through the same call the Show page "+" uses, so the item lands at the end of the open service.</summary>
    void Add(LibraryRow r)
    {
        if (r.Target is not LibraryEntry entry) return;
        LiveState.Current.AddToService(entry);
        var step = UndoStack.Edit.UndoTime;
        Refresh();
        int uses = LiveState.Current.Items.Count(i => i.Id == entry.Id);
        Done(r.Versions.Count > 1 ? $"Added the version {SongVersions.Label(entry)} to {OpenService}" : $"Added to {OpenService}", uses < 2 ? "It is the last item of the service." : $"{entry.Title} is in the service {uses} times now.", step);
    }

    /// <summary>Edits the item where it is: the service copy of an entry if the service has one, otherwise the library item alone.</summary>
    void Edit(LibraryRow r)
    {
        object target = r.Target is LibraryEntry e ? EditSession.TextItems.FirstOrDefault(i => i.Id == e.Id) ?? (object)Library.Open(e) : r.Bin?.Shader ?? r.Target;
        Opened?.Invoke();
        if (target is ServiceItem { Kind: ItemKind.Cue } cue) { _editNext = cue; return; }
        EditPage.Open(target, start: StartArrangement.Default);
    }

    // ---- Commands ----

    FrameworkElement RowOf(LibraryRow r) => Rows.ContainerFromItem(r) as FrameworkElement ?? Rows;

    void OnRowMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null and not ListViewItem) d = VisualTreeHelper.GetParent(d);
        if (d is not ListViewItem item || Rows.ItemFromContainer(item) is not LibraryRow r) return;
        e.Handled = true;
        Rows.SelectedItem = r;
        var menu = new MenuFlyout();
        FillMenu(menu, r, item);
        if (e.TryGetPosition(item, out var at)) menu.ShowAt(item, at); else menu.ShowAt(item);
    }

    void OnMoreOpening(object? sender, object e)
    {
        MoreMenu.Items.Clear();
        if (Selected is { } r) FillMenu(MoreMenu, r, MoreButton);
    }

    void OnRowKey(object sender, KeyRoutedEventArgs e)
    {
        if (Selected is not { } r) return;
        if (e.Key == Windows.System.VirtualKey.Delete) Delete(r, RowOf(r));
        else if (e.Key == Windows.System.VirtualKey.F2) Rename(r, RowOf(r));
        else if (e.Key == Windows.System.VirtualKey.Enter) { if (!e.KeyStatus.WasKeyDown) Main(r); }
        else return;
        e.Handled = true;
    }

    /// <summary>What a double click and Enter do: Show adds to the service, Edit opens the item.</summary>
    void Main(LibraryRow r)
    {
        if (Host == LibraryHost.Show && r.CanAdd) Add(r);
        else if (r.CanEdit) Edit(r);
    }

    /// <summary>The filter keeps the keyboard, so several items go in one after another: type, Enter, type, Enter.</summary>
    void OnFilterKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is Windows.System.VirtualKey.Down or Windows.System.VirtualKey.Up)
        {
            int to = Rows.SelectedIndex + (e.Key == Windows.System.VirtualKey.Down ? 1 : -1);
            if (to < 0 || to >= Rows.Items.Count) return;
            Rows.SelectedIndex = to;
            Rows.ScrollIntoView(Rows.SelectedItem);
        }
        else if (e.Key == Windows.System.VirtualKey.Enter && Selected is { } r)
        {
            if (!e.KeyStatus.WasKeyDown) Main(r);
            (e.OriginalSource as TextBox)?.SelectAll(); // The next title replaces this one.
        }
        else return;
        e.Handled = true;
    }

    /// <summary>Puts the keyboard in the filter, because the user who opens a large library looks for something.</summary>
    public void FocusFilter() => Filter.Focus(FocusState.Programmatic);

    /// <summary>The commands for one row. They are the same in the context menu and in the More menu of the details.</summary>
    void FillMenu(MenuFlyout menu, LibraryRow r, FrameworkElement at)
    {
        if (r.Bin is { } bin)
        {
            BinMenu.Fill(menu.Items, bin, at, Host == LibraryHost.Show ? () => Play(r) : null);
            return;
        }
        void Add(string text, string glyph, bool enabled, Action act) => menu.Items.Add(BinMenu.Command(text, glyph, enabled, act));
        if (r.CanAdd) Add($"Add to {OpenService}", "\uE710", true, () => this.Add(r));
        Add("Edit", "\uE70F", true, () => Edit(r));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Rename…", "\uE8AC", true, () => Rename(r, at));
        Add("Duplicate", "\uE8C8", true, () => Ask.Try("Duplicate", () =>
            _select = r.Target switch
            {
                LibraryEntry e => Library.Duplicate(e).Id,
                Theme t => ContentLists.Duplicate(t).Id,
                PropItem p => ContentLists.Duplicate(p).Id,
                StageLayout l => ContentLists.Duplicate(l).Id,
                _ => null,
            }));
        if (r.Target switch { LibraryEntry => "presentation", Theme => "theme", PropItem => "prop", StageLayout => "stage-layout", _ => null } is { } kind)
            Add("Export…", "\uEDE1", true, () => _ = ExportDialog.ShowAsync(XamlRoot, (Commands.Kinds.Of(kind), (r.Target switch { LibraryEntry e => e.Id, IContent c => c.Id, _ => Guid.Empty }).ToString())));
        if (r.Target is LibraryEntry { Kind: ItemKind.Song } song) Add("Song details…", "\uE946", true, () => SongDetails.Ask(at, Library.Open(song), Refresh));
        if (r.Target is LibraryEntry entry)
        {
            var move = new MenuFlyoutSubItem { Text = "Move to", Icon = new FontIcon { Glyph = "\uE8DE" } };
            foreach (var f in Library.FoldersOf(FolderKind.Presentations).Prepend(null))
            {
                var choice = new RadioMenuFlyoutItem { Text = f?.Name ?? "No folder", GroupName = "LibraryFolder", IsChecked = entry.FolderId == f?.Id };
                choice.Click += (_, _) => Library.MoveTo(entry, f?.Id);
                move.Items.Add(choice);
            }
            menu.Items.Add(move);
            if (entry.Kind == ItemKind.Song) AddVersions(menu, r, entry, at);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        // The text gives the reason, because a disabled menu item shows no tooltip.
        var kept = r.Target is IContent c and not LibraryEntry ? ContentLists.Kept(c) : "";
        Add(kept.Length > 0 ? $"Delete ({kept})" : r.Versions.Count > 1 ? "Delete this version" : "Delete", "\uE74D", kept.Length == 0, () => Delete(r, at));
        if (r.Versions.Count > 1) Add($"Delete the song ({r.Versions.Count} versions)", "\uE74D", true, () => Library.Delete(r.Versions.Select(v => v.Entry).ToList()));
    }

    /// <summary>What a person does with the versions of a song. Each is one undo step, and the bar under the list has its Undo.</summary>
    void AddVersions(MenuFlyout menu, LibraryRow r, LibraryEntry entry, FrameworkElement at)
    {
        void Did(string title, string message) { var step = UndoStack.Edit.UndoTime; Refresh(); Done(title, message, step); }
        menu.Items.Add(new MenuFlyoutSeparator());
        var make = new MenuFlyoutSubItem { Text = "New version for", Icon = new FontIcon { Glyph = "\uE8F4" } };
        foreach (var f in Library.FoldersOf(FolderKind.Presentations).Cast<StoredFolder?>().DefaultIfEmpty(null))
            make.Items.Add(BinMenu.Command(f?.Name ?? "No folder", "\uE8B7", true, () => Ask.Try("New version", () =>
            {
                var made = SongVersions.Make(entry, f?.Id);
                _select = made.Id;
                Did($"{made.Title} has a version for {SongVersions.Label(made)}", "It is a copy. An edit of it does not change the other versions.");
            })));
        menu.Items.Add(make);
        menu.Items.Add(BinMenu.Command("Join with another song…", "\uE71B", true, () => JoinSongs.Ask(at, entry, others =>
        {
            SongVersions.Join(others.Prepend(entry).ToList());
            Did($"{entry.Title} has {SongVersions.Of(entry).Count} versions now", "Their slides did not change.");
        })));
        if (r.Versions.Count < 2) return;
        menu.Items.Add(BinMenu.Command("Name of this version…", "\uE8EC", true, () => Ask.Show(at, VersionName(entry, out var box), "Save", () => true, () => { SongVersions.Name(entry, box.Text); Refresh(); },
            open => open.Flyout.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); })));
        menu.Items.Add(BinMenu.Command("Split off this version", "\uE8C6", true, () =>
        {
            var was = SongVersions.Label(entry);
            SongVersions.Split(entry);
            Did($"{entry.Title} ({was}) is a song of its own", "Services that use it keep it.");
        }));
    }

    static TextBox VersionName(LibraryEntry e, out TextBox box)
    {
        box = new TextBox { Header = "Name of this version", Text = e.VersionName, PlaceholderText = "Such as Easter or Short", Description = "It stands after the folder. Leave it empty when the folder says enough." };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, "VersionName");
        return box;
    }

    static void Rename(LibraryRow r, FrameworkElement at)
    {
        if (r.Bin is not null && !MediaBin.CanChange) return;
        Ask.Name(at, "Name", r.Title, "Rename", name => Ask.Try("Rename", () =>
        {
            if (r.Target is LibraryEntry e) Library.Rename(e, name);
            else if (r.Bin is { } bin) MediaBin.Rename(bin, name);
            else if (r.Target is IContent c) ContentLists.Rename(c, name);
        }));
    }

    /// <summary>Deletes the item. It asks first only when other content loses something by it.</summary>
    static void Delete(LibraryRow r, FrameworkElement at)
    {
        if (r.Target is LibraryEntry e) { Library.Delete(e); return; }
        if (r.Bin is { } bin) { BinMenu.Delete(at, bin); return; }
        if (r.Target is not IContent c || ContentLists.Kept(c).Length > 0) return;
        Ask.Delete(at, c, () => ContentLists.Delete(c));
    }

    /// <summary>Shows the way back for each delete made here, whatever the item was.</summary>
    void OnTrashChanged()
    {
        var latest = Trash.Latest;
        if (latest is null || ReferenceEquals(latest, _lastDelete)) { _lastDelete = latest; return; }
        bool isNew = _lastDelete is null || latest.Time >= _lastDelete.Time;
        _lastDelete = latest;
        if (isNew) Done($"Deleted {latest.Name}", latest.Scope == "library" && AppLibrary.IsOpen ? "It is in Settings › Library for 30 days." : "", latest);
    }

    void OnUndo(object sender, RoutedEventArgs e)
    {
        if (UndoButton.Tag is DateTime step)
        {
            // Another edit came since, so the step of this button is not the one that Undo would take.
            if (UndoStack.Edit.UndoTime == step) UndoStack.Edit.Undo();
            DoneBar.IsOpen = false;
            Refresh();
            return;
        }
        if (UndoButton.Tag is not Deleted d || !ReferenceEquals(Trash.LatestIn(d.Scope), d)) { DoneBar.IsOpen = false; return; }
        if (Trash.Undo(d.Scope) is null) return; // The app says why, and the button stays.
        Done($"{d.Name} is back", "");
    }

    // ---- Folder commands ----

    LibraryNode? NodeAt(object source, out FrameworkElement at)
    {
        var d = source as DependencyObject;
        while (d is not null and not TreeViewItem) d = VisualTreeHelper.GetParent(d);
        at = d as FrameworkElement ?? Folders;
        return d is TreeViewItem item ? Folders.NodeFromContainer(item)?.Content as LibraryNode : null;
    }

    async void OnImport(object sender, RoutedEventArgs e)
    {
        var (root, folder) = (XamlRoot, _node.Holds == FolderKind.Presentations ? _node.Folder?.Id : null);
        if (await Ask.ImportAsync(this) is not { } file) return;
        Opened?.Invoke();
        if (PowerPointFile.IsOne(file))
        {
            // The library comes back with the new presentation, so the user sees where it is.
            if (await Pages.Edit.NewFromPowerPoint.ShowAsync(root, file, onlyLibrary: true, folder: folder) is { } made) await LibraryDialog.ShowAsync(root, Host, select: Library.All.FirstOrDefault(e => e.Title == made.Title)?.Id);
            return;
        }
        MainWindow.Current?.OpenSettings(typeof(Pages.ImportPage), file);
    }

    async void OnImportSongs(object sender, RoutedEventArgs e) => await ImportSongs(await Ask.ProPresenterAsync(this));

    async void OnImportSongFolder(object sender, RoutedEventArgs e) => await ImportSongs(await Ask.FolderAsync(this, Microsoft.Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary) is { } path ? new[] { path } : []);

    async Task ImportSongs(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        var (root, folder) = (XamlRoot, _node.Holds == FolderKind.Presentations ? _node.Folder?.Name ?? "" : "");
        Opened?.Invoke();
        var made = await Pages.Edit.NewFromProPresenter.ShowAsync(root, paths, folder);
        // The library comes back with the first new song, so the user sees where it is.
        await LibraryDialog.ShowAsync(root, Host, select: made.FirstOrDefault()?.Id);
    }

    void OnNewFolder(object sender, RoutedEventArgs e) => NewFolder(NewFolderButton, _node.Holds);

    void NewFolder(FrameworkElement at, FolderKind kind)
    {
        if (kind != FolderKind.Presentations && !MediaBin.CanChange) kind = FolderKind.Presentations;
        Ask.Name(at, kind switch { FolderKind.Media => "New media folder", FolderKind.Audio => "New audio folder", _ => "New presentation folder" }, "", "Create", name => Ask.Try("New folder", () =>
        {
            var f = Library.AddFolder(kind, name);
            _open.Add(kind switch { FolderKind.Media => "media", FolderKind.Audio => "audio", _ => "folders" });
            foreach (var n in Folders.RootNodes) if (n.Content is LibraryNode l && _open.Contains(l.Key)) n.IsExpanded = true;
            _node = new LibraryNode($"folder:{f.Id}", f.Name, _ => false, f, kind); // The refresh finds the real node by this key.
            Filter.Text = "";
        }));
    }

    void OnFolderMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        var n = NodeAt(e.OriginalSource, out var at);
        e.Handled = true;
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("New folder…", "\uE8F4", true, () => NewFolder(at, (n ?? _node).Holds)));
        if (n?.Folder is { } f)
        {
            bool can = f.Kind == FolderKind.Presentations || MediaBin.CanChange;
            menu.Items.Add(BinMenu.Command("Rename…", "\uE8AC", can, () => RenameFolder(f, at)));
            menu.Items.Add(BinMenu.Command("Delete folder", "\uE74D", can, () => DeleteFolder(f)));
        }
        if (e.TryGetPosition(at, out var point)) menu.ShowAt(at, point); else menu.ShowAt(at);
    }

    void OnFolderKey(object sender, KeyRoutedEventArgs e)
    {
        if (NodeAt(e.OriginalSource, out var at)?.Folder is not { } f || (f.Kind != FolderKind.Presentations && !MediaBin.CanChange)) return;
        if (e.Key == Windows.System.VirtualKey.Delete) DeleteFolder(f);
        else if (e.Key == Windows.System.VirtualKey.F2) RenameFolder(f, at);
        else return;
        e.Handled = true;
    }

    static void RenameFolder(StoredFolder f, FrameworkElement at) => Ask.Name(at, "Name", f.Name, "Rename", name => Ask.Try("Rename", () => Library.RenameFolder(f, name)));

    /// <summary>Deletes the folder only. What was in it stays in the library, in no folder.</summary>
    static void DeleteFolder(StoredFolder f) => Ask.Try("Delete folder", () => Library.DeleteFolder(f));

    /// <param name="undo">The delete that the button takes back, or the time of the edit; null for no button.</param>
    void Done(string title, string message, object? undo = null)
    {
        UndoButton.Tag = undo;
        UndoButton.Visibility = Vis(undo is not null);
        DoneBar.Title = title;
        DoneBar.Message = message;
        DoneBar.IsOpen = true;
    }
}

/// <summary>Opens the library in a dialog over the page, wide enough for the folders, the list and the details.</summary>
public static class LibraryDialog
{
    // WinUI allows one open ContentDialog per window; a second ShowAsync throws and ends the app.
    static bool _open;

    public static async Task ShowAsync(XamlRoot root, LibraryHost host, bool services = false, Guid? select = null)
    {
        if (_open) return;
        var browser = new LibraryBrowser
        {
            Host = host, _select = select,
            Width = 940,
            // The window can be as short as 700; leave room for the dialog title and its button row.
            Height = Math.Clamp(root.Size.Height - 240, 360, 600),
        };
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Library",
            Content = browser,
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.None,
            // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        dialog.Resources["ContentDialogMaxWidth"] = 1040.0;
        dialog.Resources["ContentDialogMaxHeight"] = 860.0;
        browser.Opened += dialog.Hide;
        if (services) browser.Loaded += (_, _) => browser.ShowServices();
        dialog.Opened += (_, _) => browser.FocusFilter();
        _open = true;
        try { await dialog.AskAsync(); }
        finally { _open = false; }
        if (browser._editNext is { } cue) await CueDialog.EditAsync(root, cue);
    }
}
