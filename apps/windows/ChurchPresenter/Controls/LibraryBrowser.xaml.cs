using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>Every kind of content the library lists. The tree shows one kind, one folder of it, or all of them.</summary>
public enum LibraryKind { Song, Scripture, Presentation, Media, Audio, Theme, Prop, StageLayout }

/// <summary>Which page opened the library. It decides the main action: Show adds to the service, Edit opens the item.</summary>
public enum LibraryHost { Show, Edit }

/// <summary>One line of the library. Target is the object itself: a LibraryEntry, SourceCatalog.Entry, Theme, PropItem or StageLayout.</summary>
public sealed class LibraryRow
{
    public string Title { get; init; } = "";
    public LibraryKind Kind { get; init; }
    public string Folder { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Length { get; init; } = "";
    public bool Missing { get; init; }
    public object Target { get; init; } = null!;

    public string Glyph => Kind switch
    {
        LibraryKind.Song => Glyphs.Song,
        LibraryKind.Scripture => Glyphs.Scripture,
        LibraryKind.Presentation => Glyphs.Presentation,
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
    public Visibility MissingVisibility => Missing ? Visibility.Visible : Visibility.Collapsed;
    public string SpokenName => Missing ? $"{Title}, file missing" : Title;
    /// <summary>Items that can join a service as their own item: songs, scripture and presentations.</summary>
    public bool CanAdd => Target is LibraryEntry;
    /// <summary>Everything but media and audio files opens in an editor.</summary>
    public bool CanEdit => Kind is not (LibraryKind.Media or LibraryKind.Audio);
    public bool CanPlay => Kind is LibraryKind.Media or LibraryKind.Audio;

    /// <summary>The whole library, read fresh, so items made in the Edit page or added to the service show at once.</summary>
    public static List<LibraryRow> All()
    {
        var rows = new List<LibraryRow>();
        foreach (var e in Library.All)
            rows.Add(new()
            {
                Title = e.Title, Folder = e.Folder, Target = e,
                Kind = e.Kind switch { ItemKind.Song => LibraryKind.Song, ItemKind.Scripture => LibraryKind.Scripture, _ => LibraryKind.Presentation },
                // A song's arrangements stay in view: the operator checks them before the service.
                Detail = e.Kind == ItemKind.Song ? $"{e.Folder} · {e.Detail}" : $"{e.KindName} · {e.SlidesText}",
            });
        foreach (var s in SourceCatalog.All)
            rows.Add(new()
            {
                Title = s.Name, Folder = s.Folder, Target = s, Missing = s.Missing, Length = s.Length,
                Kind = s.Layer == "audio" ? LibraryKind.Audio : LibraryKind.Media,
                Detail = s.Detail.Length > 0 ? s.Detail : s.Folder,
            });
        foreach (var t in ThemeCatalog.All)
            rows.Add(new() { Title = t.Name, Kind = LibraryKind.Theme, Target = t, Detail = t.Slides.Count == 1 ? "Theme · 1 slide" : $"Theme · {t.Slides.Count} slides" });
        foreach (var p in ShowPage.PropCatalog)
            rows.Add(new() { Title = p.Name, Kind = LibraryKind.Prop, Target = p, Detail = p.Meta });
        foreach (var l in StageLayout.All)
            rows.Add(new() { Title = l.Name, Kind = LibraryKind.StageLayout, Target = l, Detail = l.Detail });
        return rows;
    }
}

/// <summary>A folder in the library tree: a filter over the rows.</summary>
public sealed record LibraryNode(string Label, Func<LibraryRow, bool> Match)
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
    TreeViewNode _servicesNode = null!;

    /// <summary>Raised when the item opened in the Edit page, so a dialog that hosts this control can close.</summary>
    public event Action? Opened;

    public LibraryHost Host { get; set; } = LibraryHost.Show;

    public LibraryBrowser()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    /// <summary>Reads the library again and keeps the folder and the filter, so the list shows what changed.</summary>
    public void Refresh()
    {
        _all = LibraryRow.All();
        if (Folders.RootNodes.Count == 0) BuildTree();
        // Play is a live action, so only the Show page offers it; the main action is the accent button.
        AddButton.Style = (Style)Application.Current.Resources[Host == LibraryHost.Show ? "AccentButtonStyle" : "DefaultButtonStyle"];
        EditButton.Style = (Style)Application.Current.Resources[Host == LibraryHost.Edit ? "AccentButtonStyle" : "DefaultButtonStyle"];
        AddButton.Content = $"Add to {OpenService}";
        Show(_node);
    }

    /// <summary>Opens the Services folder, as the Show page's service picker asks for it.</summary>
    public void ShowServices()
    {
        if (Folders.RootNodes.Count == 0) { _all = LibraryRow.All(); BuildTree(); }
        Folders.SelectedNode = _servicesNode;
        Show((LibraryNode)_servicesNode.Content);
    }

    static TreeViewNode N(string label, Func<LibraryRow, bool> match, bool expanded = false) =>
        new() { Content = new LibraryNode(label, match), IsExpanded = expanded };

    void Add(TreeViewNode parent, IEnumerable<string> folders, LibraryKind kind)
    {
        foreach (var f in folders) parent.Children.Add(N(f, r => r.Kind == kind && r.Folder == f));
    }

    void BuildTree()
    {
        var all = N("All content", _ => true);
        var songs = N("Songs", r => r.Kind == LibraryKind.Song, true);
        Add(songs, _all.Where(r => r.Kind == LibraryKind.Song).Select(r => r.Folder).Distinct(), LibraryKind.Song);
        var presentations = N("Presentations", r => r.Kind == LibraryKind.Presentation);
        Add(presentations, _all.Where(r => r.Kind == LibraryKind.Presentation).Select(r => r.Folder).Distinct(), LibraryKind.Presentation);
        var media = N("Media", r => r.Kind == LibraryKind.Media);
        Add(media, _all.Where(r => r.Kind == LibraryKind.Media).Select(r => r.Folder).Distinct(), LibraryKind.Media);
        var audio = N("Audio", r => r.Kind == LibraryKind.Audio);
        Add(audio, _all.Where(r => r.Kind == LibraryKind.Audio).Select(r => r.Folder).Distinct(), LibraryKind.Audio);
        // A service folder lists the library items that the service uses, as the Library page did.
        _servicesNode = N("Services", r => UsedIn(r).Count > 0);
        foreach (var s in Library.Services)
        {
            var name = Short(s);
            _servicesNode.Children.Add(N(s, r => UsedIn(r).Contains(name)));
        }
        foreach (var n in new[] { all, songs, N("Scripture", r => r.Kind == LibraryKind.Scripture), presentations, media, audio,
                     N("Themes", r => r.Kind == LibraryKind.Theme), N("Props", r => r.Kind == LibraryKind.Prop),
                     N("Stage layouts", r => r.Kind == LibraryKind.StageLayout), _servicesNode })
            Folders.RootNodes.Add(n);
        Folders.SelectedNode = all;
        _node = (LibraryNode)all.Content;
    }

    static string Short(string service) => service.Split(" · ")[0];

    /// <summary>The service the Show page picker has open, by the name the picker shows.</summary>
    static string OpenService => Plans.Current.Name;

    /// <summary>The services that use an entry: the planned ones, and the open service once the entry is added to it.</summary>
    static List<string> UsedIn(LibraryRow r)
    {
        if (r.Target is not LibraryEntry e) return [];
        var used = e.UsedIn.ToList();
        var live = LiveState.Current;
        if (live.Items.Any(i => i.Title == e.Title) && !used.Contains(OpenService)) used.Add(OpenService);
        return used;
    }

    void OnFolderInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeViewNode { Content: LibraryNode n }) Show(n);
    }

    void OnFilterChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Show(_node);

    void Show(LibraryNode n)
    {
        _node = n;
        var q = Filter.Text.Trim();
        var keep = Rows.SelectedItem as LibraryRow;
        var rows = _all.Where(n.Match).Where(r => q.Length == 0 || r.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Detail.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        Rows.ItemsSource = rows;
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Details.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (rows.Count == 0) return;
        Rows.SelectedItem = rows.FirstOrDefault(r => keep is not null && ReferenceEquals(r.Target, keep.Target)) ?? rows[0];
    }

    LibraryRow? Selected => Rows.SelectedItem as LibraryRow;

    void OnRowChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is not { } r) return;
        DoneBar.IsOpen = false;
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
            e.Kind == ItemKind.Song ? $"{e.SlidesText} · groups {e.Groups} · {e.Arrangements} arrangement{(e.Arrangements == 1 ? "" : "s")}" : e.SlidesText,
            e.ThemeText,
            (UsedIn(r) is { Count: > 0 } u ? string.Join(", ", u) : "Not in a service") + (e.Modified.Length > 0 ? $"\nChanged {e.Modified}" : "")),
        SourceCatalog.Entry s => (string.Join(" · ", new[] { s.Detail, s.Length }.Where(x => x.Length > 0)), "", ""),
        Theme t => (string.Join(", ", t.Slides.Select(x => x.Name)), "",
            Library.All.Where(e => e.Theme.StartsWith(t.Name + "/", StringComparison.Ordinal)).Select(e => e.Title).ToList() is { Count: > 0 } users
                ? string.Join(", ", users) : "No library item uses it"),
        PropItem p => (p.Meta, "", ""),
        StageLayout l => (string.Join(", ", l.Regions.Select(x => x.Label)), "",
            string.Join(", ", LiveState.Current.ScreensIn(ScreenGroup.Stage).Where(sc => sc.Look == l.Name).Select(sc => sc.Name)) is { Length: > 0 } screens ? screens : "No stage screen uses it"),
        _ => ("", "", ""),
    };

    /// <summary>
    /// A first look at the item: a song or scripture shows its first words over the transparent backdrop, as slide thumbnails
    /// do; a presentation its first slide on a dark card; a stage layout its schematic. Media and props show no preview.
    /// </summary>
    void Preview(LibraryRow r)
    {
        PreviewStage.Visibility = Visibility.Collapsed;
        PreviewText.Text = "";
        PreviewCard.Visibility = Visibility.Visible;
        switch (r.Target)
        {
            case LibraryEntry e:
                PreviewText.Text = e.Parts.Length > 0 ? e.Parts[0].Text : e.Title.Replace("Sermon: ", "");
                PreviewCard.Background = e.Kind is ItemKind.Song or ItemKind.Scripture ? ThumbView.TransparentBackdrop()
                    : new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1), GradientStops = { new() { Color = Color.FromArgb(255, 0x1d, 0x2b, 0x53) }, new() { Color = Color.FromArgb(255, 0x3b, 0x1f, 0x4f), Offset = 1 } } };
                break;
            case StageLayout l:
                PreviewStage.Layout = l;
                PreviewStage.Visibility = Visibility.Visible;
                PreviewCard.Background = new SolidColorBrush(Microsoft.UI.Colors.Black);
                break;
            default:
                PreviewCard.Visibility = Visibility.Collapsed;
                break;
        }
    }

    void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (Selected is not { } r) return;
        if (Host == LibraryHost.Show && r.CanAdd) Add(r);
        else if (r.CanEdit) Edit(r);
    }

    void OnAdd(object sender, RoutedEventArgs e) { if (Selected is { } r) Add(r); }
    void OnEdit(object sender, RoutedEventArgs e) { if (Selected is { } r) Edit(r); }

    void OnPlay(object sender, RoutedEventArgs e)
    {
        if (Selected is not { Target: SourceCatalog.Entry s }) return;
        LiveState.Current.Cue(s.Layer, s.Cue);
        Done($"Playing {s.Name}", "");
    }

    /// <summary>Adds through the same call the Show page "+" uses, so the item lands at the end of the open service.</summary>
    void Add(LibraryRow r)
    {
        if (r.Target is not LibraryEntry entry) return;
        LiveState.Current.AddToService(entry);
        _all = LibraryRow.All();
        Show(_node);
        Done($"Added to {OpenService}", "It is the last item of the service.");
    }

    /// <summary>Edits the item where it is: the service copy of an entry if the service has one, otherwise the library item alone.</summary>
    void Edit(LibraryRow r)
    {
        object target = r.Target is LibraryEntry e ? EditSession.TextItems.FirstOrDefault(i => i.Title == e.Title) ?? (object)Library.Open(e) : r.Target;
        Opened?.Invoke();
        EditPage.Open(target, start: StartArrangement.Default);
    }

    void Done(string title, string message)
    {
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

    public static async Task ShowAsync(XamlRoot root, LibraryHost host, bool services = false)
    {
        if (_open) return;
        var browser = new LibraryBrowser
        {
            Host = host,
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
        _open = true;
        try { await dialog.ShowAsync(); }
        finally { _open = false; }
    }
}
