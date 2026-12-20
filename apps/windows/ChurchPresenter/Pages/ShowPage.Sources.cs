using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Pages;

// ---- Item models for the source panes, the media bin and props ----

public sealed class BinFolder
{
    public string Name { get; init; } = "";
    public string Glyph { get; init; } = "";
    public int Count { get; set; }
    public string CountText => Count.ToString();
    /// <summary>A list item without a name reads out as its type, so screen readers get the folder and its count.</summary>
    public override string ToString() => $"{Name}, {Count}";
}

public sealed class BinSection : List<BinFolder>
{
    public BinSection(string name, IEnumerable<BinFolder> folders) : base(folders) => Name = name;
    public string Name { get; }
}

public sealed class MediaItem : Observable, ISelectable
{
    bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    public string Name { get; init; } = "";
    public string Folder { get; init; } = "";
    public string Meta { get; init; } = "";
    public string Length { get; init; } = "";
    public string KindGlyph { get; init; } = "";
    public Brush Fill { get; init; } = null!;
    public bool HasLength => Length.Length > 0;
    bool _live;
    public bool IsLive { get => _live; set { if (Set(ref _live, value)) Raise(nameof(LiveVisibility)); } }
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class AudioItem : Observable, ISelectable
{
    bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Folder { get; init; } = "";
    public string Length { get; init; } = "";
    public string Glyph { get; init; } = "";
    public Brush Fill { get; init; } = null!;
    bool _live;
    public bool IsLive { get => _live; set { if (Set(ref _live, value)) Raise(nameof(LiveVisibility)); } }
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>A prop with its placement on a 160×90 thumbnail of the output.</summary>
public sealed class PropItem : Observable, ISelectable
{
    bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    // Editable in the Props editor. The placement is an anchor (HAlign, VAlign) and a margin from it, so a corner
    // prop stays in its corner on any screen size. Units are 1/12 of an output pixel on a 1920×1080 frame (160×90).
    string _name = "", _meta = "", _mark = "", _transition = "Dissolve";
    Brush _fill = null!;
    double _w, _h;
    Thickness _place;
    HorizontalAlignment _hAlign;
    VerticalAlignment _vAlign;
    Windows.UI.Color _markColor = Microsoft.UI.Colors.White, _editorBackground = Microsoft.UI.Colors.Black;
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(Tip)); } }
    public string Meta { get => _meta; set => Set(ref _meta, value); }
    /// <summary>The words on the prop.</summary>
    public string Mark { get => _mark; set => Set(ref _mark, value); }
    public Brush Fill { get => _fill; set => Set(ref _fill, value); }
    /// <summary>The fill as a color, for the editor. Setting it replaces <see cref="Fill"/>.</summary>
    public Windows.UI.Color FillColor { get => (Fill as SolidColorBrush)?.Color ?? Microsoft.UI.Colors.Transparent; set { Fill = new SolidColorBrush(value); Raise(nameof(FillColor)); } }
    public Windows.UI.Color MarkColor { get => _markColor; set => Set(ref _markColor, value); }
    public double W { get => _w; set => Set(ref _w, Math.Max(1, value)); }
    public double H { get => _h; set => Set(ref _h, Math.Max(1, value)); }
    public Thickness Place { get => _place; set => Set(ref _place, value); }
    public HorizontalAlignment HAlign { get => _hAlign; set => Set(ref _hAlign, value); }
    public VerticalAlignment VAlign { get => _vAlign; set => Set(ref _vAlign, value); }
    /// <summary>The prop's own transition, which replaces the Props panel transition, as in ProPresenter.</summary>
    public string Transition { get => _transition; set => Set(ref _transition, value); }
    /// <summary>Drawn behind the prop in the editor only, to see it better. Never on a screen.</summary>
    public Windows.UI.Color EditorBackground { get => _editorBackground; set => Set(ref _editorBackground, value); }
    bool _live;
    public bool IsLive { get => _live; set { if (Set(ref _live, value)) { Raise(nameof(LiveVisibility)); Raise(nameof(Tip)); Raise(nameof(Status)); Raise(nameof(Counting)); } } }
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;
    public string Tip => Counting ? $"{Name} is on and clears in {Span(ClearsIn)}. Click to clear it now." : IsLive ? $"{Name} is on. Click to clear it." : AutoClear > 0 ? $"Show {Name} for {Span(AutoClear)}" : $"Show {Name}";

    double _auto, _left;
    /// <summary>Seconds the prop stays before it clears by itself; 0 for until cleared.</summary>
    public double AutoClear { get => _auto; set { if (Set(ref _auto, value)) { Raise(nameof(Tip)); Raise(nameof(AutoVisibility)); } } }
    /// <summary>Seconds left on air, while it counts down.</summary>
    public double ClearsIn { get => _left; set { if (Set(ref _left, value)) { Raise(nameof(Status)); Raise(nameof(Counting)); } } }
    public bool Counting => IsLive && ClearsIn > 0;
    public Visibility AutoVisibility => AutoClear > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Live info only: the countdown while the prop is up. Placement and screens show in the thumbnail.</summary>
    public string Status => Counting ? Span(ClearsIn) : "";
    public static string Span(double s) => s >= 60 ? $"{(int)s / 60}:{(int)s % 60:00}" : $"{s:0} s";
}

public sealed partial class ShowPage
{
    readonly List<MediaItem> _media = MediaData();
    readonly List<AudioItem> _audio = AudioData();
    /// <summary>The props, shared with the output views, which draw the one that is on.</summary>
    internal static readonly List<PropItem> PropCatalog = PropData();
    readonly List<PropItem> _props = PropCatalog;
    List<BinFolder> _mediaFolders = [];
    List<BinFolder> _audioFolders = [];

    void InitSources()
    {

        _mediaFolders = Folders(_media.Select(m => m.Folder), ("Backgrounds", "\uEB9F"), ("Countdowns", "\uE916"), ("Videos", "\uE714"), ("Video inputs", "\uE722"));
        _audioFolders = Folders(_audio.Select(a => a.Folder), ("Pre-service", "\uEC4F"), ("Walk-in and out", "\uE8EE"), ("Sound effects", "\uE767"));
        BinSource.Source = new List<BinSection> { new("Media", _mediaFolders), new("Audio", _audioFolders) };
        BinFolders.SelectedIndex = 0;
        SetMediaPane(true);

        PanelProps.ItemsSource = _props;
        // Arrow keys select in these lists (the overlay, not a focus rectangle); a click or Enter cues.
        _mediaSel = new CueSelection(MediaGrid);
        _audioSel = new CueSelection(AudioGrid);
        _propSel = new CueSelection(PanelProps);
        foreach (var list in new UIElement[] { MediaGrid, AudioGrid, PanelProps })
            list.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) => _cuePressMods = e.KeyModifiers), true);
    }

    static List<BinFolder> Folders(IEnumerable<string> used, params (string name, string glyph)[] defs)
    {
        var counts = used.GroupBy(u => u).ToDictionary(g => g.Key, g => g.Count());
        var list = new List<BinFolder> { new() { Name = "All", Glyph = "\uE8A9", Count = counts.Values.Sum() } };
        list.AddRange(defs.Select(d => new BinFolder { Name = d.name, Glyph = d.glyph, Count = counts.GetValueOrDefault(d.name) }));
        return list;
    }

    /// <summary>Marks the media and prop cards that are on air.</summary>
    void RefreshSources()
    {
        var media = _live.L("media");
        foreach (var m in _media) m.IsLive = media.IsOn && media.Content == m.Name;
        var props = _live.L("props");
        foreach (var p in _props)
        {
            p.IsLive = props.IsOn && props.Content == p.Name;
            p.AutoClear = _live.PropAutoClear(p.Name);
            p.ClearsIn = p.IsLive ? _live.PropClearLeft : 0;
        }
        var audio = _live.L("audio");
        foreach (var a in _audio) a.IsLive = audio.IsOn && audio.Content.StartsWith(a.Title, StringComparison.Ordinal);
    }

    // ---- Media pane ----
    readonly List<BinFolder> _binHistory = [];
    int _binAt = -1;
    bool _navigating;

    void OnBinFolderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BinFolders.SelectedItem is not BinFolder f) return;
        if (!_navigating)
        {
            _binHistory.RemoveRange(_binAt + 1, _binHistory.Count - _binAt - 1);
            _binHistory.Add(f);
            _binAt = _binHistory.Count - 1;
        }
        BinBack.IsEnabled = _binAt > 0;
        BinForward.IsEnabled = _binAt < _binHistory.Count - 1;
        bool audio = _audioFolders.Contains(f);
        BinCrumbs.ItemsSource = new[] { audio ? "Audio" : "Media", f.Name == "All" ? $"All {(audio ? "audio" : "media")}" : f.Name };
        FillBin();
    }

    /// <summary>Shows the open folder through the filter. Audio has no grid sizes, so the view controls apply to media only.</summary>
    void FillBin()
    {
        if (BinFolders.SelectedItem is not BinFolder f || AudioGrid is null) return;
        bool all = f.Name == "All", audio = _audioFolders.Contains(f);
        var q = BinFilter.Text.Trim();
        int n;
        if (audio)
        {
            var items = _audio.Where(a => (all || a.Folder == f.Name) && (q.Length == 0 || a.Title.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
            AudioGrid.ItemsSource = items;
            n = items.Count;
            BinCount.Text = Count(n, "file");
        }
        else
        {
            var items = _media.Where(m => (all || m.Folder == f.Name) && (q.Length == 0 || m.Name.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
            MediaGrid.ItemsSource = items;
            n = items.Count;
            BinCount.Text = Count(n, "item");
        }
        MediaGrid.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        AudioGrid.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        BinViewMode.IsEnabled = BinSizePanel.IsHitTestVisible = !audio;
        BinSizePanel.Opacity = audio ? 0.4 : 1;
        BinEmpty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        BinCount.Visibility = q.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnBinFilter(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => FillBin();

    void GoBin(int at)
    {
        _binAt = at;
        _navigating = true;
        BinFolders.SelectedItem = _binHistory[at];
        _navigating = false;
    }

    void OnBinBack(object sender, RoutedEventArgs e) { if (_binAt > 0) GoBin(_binAt - 1); }
    void OnBinForward(object sender, RoutedEventArgs e) { if (_binAt < _binHistory.Count - 1) GoBin(_binAt + 1); }

    void OnCrumbClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Index != 0 || BinFolders.SelectedItem is not BinFolder f) return;
        BinFolders.SelectedItem = (_audioFolders.Contains(f) ? _audioFolders : _mediaFolders)[0];
    }

    UniformGridLayout? _binGridLayout;
    IElementFactory? _binGridTemplate;

    void OnBinViewChanged(object? sender, EventArgs e)
    {
        if (MediaGrid is null || BinSizePanel is null) return;
        _binGridLayout ??= (UniformGridLayout)MediaGrid.Layout;
        _binGridTemplate ??= MediaGrid.ItemTemplate;
        bool table = BinViewMode.SelectedIndex == 1;
        MediaGrid.Layout = table ? new StackLayout { Spacing = 2 } : _binGridLayout;
        MediaGrid.ItemTemplate = table ? (DataTemplate)Resources["MediaRowTemplate"] : _binGridTemplate;
        BinSizePanel.Visibility = table ? Visibility.Collapsed : Visibility.Visible;
    }

    void OnBinSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (MediaGrid?.Layout is UniformGridLayout g) g.MinItemWidth = e.NewValue;
    }

    static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    CueSelection? _mediaSel, _audioSel, _propSel;

    /// <summary>Ctrl+click selects, as on the slide cards; returns true when it did, so the click does not cue.</summary>
    /// <summary>The modifiers of the last press on a cue list. ItemInvoked carries none, so this backs up the key state.</summary>
    static Windows.System.VirtualKeyModifiers _cuePressMods;

    static bool CtrlSelect(CueSelection? sel, object item)
    {
        var mods = _cuePressMods;
        _cuePressMods = Windows.System.VirtualKeyModifiers.None;
        bool held = CueSelection.CtrlDown()
            || mods.HasFlag(Windows.System.VirtualKeyModifiers.Control) || mods.HasFlag(Windows.System.VirtualKeyModifiers.Shift);
        if (sel is null || item is not ISelectable s || !held) return false;
        sel.Toggle(s);
        return true;
    }

    void OnMediaInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not MediaItem m || CtrlSelect(_mediaSel, m)) return;
        if (m.Meta.Contains("missing", StringComparison.OrdinalIgnoreCase)) return; // Nothing to play: keep what is on air.
        var (a, b) = Tints(m.Fill);
        var kind = m.KindGlyph == Still ? MediaKind.Image : MediaKind.Video;
        _live.Cue("media", new LayerCue(m.Name, kind, LayerCue.Seconds(m.Length), m.KindGlyph == Loop, TintA: a, TintB: b));
    }

    /// <summary>Plays an audio file on the audio layer, replacing what played there.</summary>
    void OnAudioInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not AudioItem t || CtrlSelect(_audioSel, t)) return;
        _live.Cue("audio", new LayerCue($"{t.Title} · {t.Artist}", MediaKind.Audio, LayerCue.Seconds(t.Length), t.Glyph == Loop));
    }

    static (Color?, Color?) Tints(Brush fill) =>
        fill is LinearGradientBrush { GradientStops.Count: >= 2 } g ? (g.GradientStops[0].Color, g.GradientStops[^1].Color) : (null, null);

    /// <summary>Fills the catalog macros play from: every media and audio bin item, with its cue.</summary>
    internal static void BuildSourceCatalog()
    {
        SourceCatalog.All.Clear();
        foreach (var m in MediaData())
        {
            var (a, b) = Tints(m.Fill);
            var kind = m.KindGlyph == Still ? MediaKind.Image : MediaKind.Video;
            SourceCatalog.All.Add(new(m.Name, "media", new LayerCue(m.Name, kind, LayerCue.Seconds(m.Length), m.KindGlyph == Loop, TintA: a, TintB: b),
                m.Meta.Contains("missing", StringComparison.OrdinalIgnoreCase), m.Folder, m.Meta, m.Length));
        }
        foreach (var t in AudioData())
            SourceCatalog.All.Add(new(t.Title, "audio", new LayerCue($"{t.Title} · {t.Artist}", MediaKind.Audio, LayerCue.Seconds(t.Length), t.Glyph == Loop), false, t.Folder, t.Artist, t.Length));
    }

    // ---- Props ----
    void OnPropInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not PropItem p || CtrlSelect(_propSel, p)) return;
        _live.SetProp(p.IsLive ? "" : p.Name);
    }

    PropItem? _menuProp;
    static readonly (string Text, double Seconds)[] AutoClearChoices = [("Never", 0), ("10 s", 10), ("30 s", 30), ("1 min", 60), ("5 min", 300)];

    /// <summary>One menu for all prop cards: it reads the card it opened on and checks that prop's auto-clear.</summary>
    void OnPropMenuOpening(object? sender, object e)
    {
        if (sender is not MenuFlyout menu) return;
        // An ItemContainer has no DataContext, so the card carries its prop in Tag.
        _menuProp = menu.Target is FrameworkElement { Tag: PropItem p } ? p : null;
        if (_menuProp is null) return;
        // The page's resource dictionary cannot name elements, so the items are found by position: Show, then Clear after.
        var PropMenuShow = (MenuFlyoutItem)menu.Items[0];
        var PropMenuAuto = (MenuFlyoutSubItem)menu.Items[1];
        PropMenuShow.Text = _menuProp.IsLive ? "Clear" : "Show";
        PropMenuShow.Icon = new FontIcon { Glyph = _menuProp.IsLive ? "\uE894" : "\uE768" };
        PropMenuAuto.Items.Clear();
        foreach (var (text, seconds) in AutoClearChoices)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "PropAuto", IsChecked = _menuProp.AutoClear == seconds };
            item.Click += (_, _) => { if (_menuProp is { } prop) { _live.SetPropAutoClear(prop.Name, seconds); RefreshSources(); } };
            PropMenuAuto.Items.Add(item);
        }
    }

    void OnPropMenuShow(object sender, RoutedEventArgs e)
    {
        if (_menuProp is { } p) _live.SetProp(p.IsLive ? "" : p.Name);
    }

    // ---- Dummy content ----
    static Brush Grad(uint a, uint b) => new LinearGradientBrush
    {
        StartPoint = new(0, 0), EndPoint = new(1, 1),
        GradientStops = { new GradientStop { Color = C(a), Offset = 0 }, new GradientStop { Color = C(b), Offset = 1 } },
    };
    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    static Brush Solid(uint rgb) => new SolidColorBrush(C(rgb));

    const string Loop = "\uE8EE", Still = "\uEB9F", Video = "\uE714", Timer = "\uE916", Camera = "\uE722";

    static List<MediaItem> MediaData() =>
    [
        new() { Name = "Worship loop (blue)", Folder = "Backgrounds", KindGlyph = Loop, Length = "0:45", Meta = "Loop · 4K", Fill = Grad(0x4a2a14, 0x21152b) },
        new() { Name = "Lights bokeh", Folder = "Backgrounds", KindGlyph = Loop, Length = "1:12", Meta = "Loop · 1080p", Fill = Grad(0x2c1747, 0x14233f) },
        new() { Name = "Cross still", Folder = "Backgrounds", KindGlyph = Still, Meta = "Image · 3840×2160", Fill = Grad(0x3a3a3a, 0x151515) },
        new() { Name = "Sunrise over the hills, slow drone", Folder = "Backgrounds", KindGlyph = Loop, Length = "2:30", Meta = "Loop · 4K", Fill = Grad(0x5c3a0e, 0x2a1f1f) },
        new() { Name = "Ocean slow", Folder = "Backgrounds", KindGlyph = Loop, Length = "0:58", Meta = "Loop · 1080p", Fill = Grad(0x0e4a5c, 0x0f1f2a) },
        new() { Name = "Paper texture warm", Folder = "Backgrounds", KindGlyph = Still, Meta = "Image · 1920×1080", Fill = Grad(0x5a4a36, 0x2b2218) },
        new() { Name = "Countdown 5 min", Folder = "Countdowns", KindGlyph = Timer, Length = "5:00", Meta = "Video · ends on logo", Fill = Grad(0x1d2b53, 0x0f172a) },
        new() { Name = "Countdown 10 min", Folder = "Countdowns", KindGlyph = Timer, Length = "10:00", Meta = "Video · ends on logo", Fill = Grad(0x1d3b53, 0x0f1a2a) },
        new() { Name = "Baptism video", Folder = "Videos", KindGlyph = Video, Length = "3:42", Meta = "Video · file missing", Fill = Grad(0x123b33, 0x1b2238) },
        new() { Name = "Welcome bumper", Folder = "Videos", KindGlyph = Video, Length = "0:32", Meta = "Video · with audio", Fill = Grad(0x0e3a5c, 0x2a1f4f) },
        new() { Name = "Missions update: Kenya", Folder = "Videos", KindGlyph = Video, Length = "4:18", Meta = "Video · with audio", Fill = Grad(0x4a3a14, 0x1f1a0b) },
        new() { Name = "Camera 1 · Pulpit", Folder = "Video inputs", KindGlyph = Camera, Meta = "NDI · signal", Fill = Grad(0x262626, 0x0d0d0d) },
        new() { Name = "Camera 2 · Wide", Folder = "Video inputs", KindGlyph = Camera, Meta = "SDI · no signal", Fill = Grad(0x1a1a1a, 0x0a0a0a) },
    ];

    static List<AudioItem> AudioData() =>
    [
        new() { Title = "Holy Forever", Artist = "Chris Tomlin", Folder = "Pre-service", Length = "5:21", Glyph = "\uEC4F", Fill = Grad(0x1e3a8a, 0x6d28d9) },
        new() { Title = "Firm Foundation", Artist = "Cody Carnes", Folder = "Pre-service", Length = "4:44", Glyph = "\uEC4F", Fill = Grad(0x065f46, 0x1e3a8a) },
        new() { Title = "Gratitude", Artist = "Brandon Lake", Folder = "Pre-service", Length = "4:51", Glyph = "\uEC4F", Fill = Grad(0x3b82f6, 0xa855f7) },
        new() { Title = "Same God", Artist = "Elevation Worship", Folder = "Pre-service", Length = "6:02", Glyph = "\uEC4F", Fill = Grad(0x9a3412, 0x7c2d12) },
        new() { Title = "Walk-in pad (C major)", Artist = "Ambient pad · loops", Folder = "Walk-in and out", Length = "12:00", Glyph = "\uE8EE", Fill = Grad(0x334155, 0x0f172a) },
        new() { Title = "Walk-out instrumental", Artist = "House band recording", Folder = "Walk-in and out", Length = "3:58", Glyph = "\uE8EE", Fill = Grad(0x713f12, 0x292524) },
        new() { Title = "Countdown riser", Artist = "Sound effect", Folder = "Sound effects", Length = "0:08", Glyph = "\uE767", Fill = Grad(0x52525b, 0x27272a) },
        new() { Title = "Soft chime", Artist = "Sound effect", Folder = "Sound effects", Length = "0:02", Glyph = "\uE767", Fill = Grad(0x52525b, 0x27272a) },
    ];

    static List<PropItem> PropData() =>
    [
        new() { Name = "Lower-third logo", Meta = "Bottom left · all screens", Mark = "NCBF", Fill = Solid(0x2563eb), W = 40, H = 12, Place = new(12, 0, 0, 12), HAlign = HorizontalAlignment.Left, VAlign = VerticalAlignment.Bottom },
        new() { Name = "LIVE bug", Meta = "Top right · stream only", Mark = "LIVE", Fill = Solid(0xdc2626), W = 22, H = 10, Place = new(0, 10, 10, 0), HAlign = HorizontalAlignment.Right, VAlign = VerticalAlignment.Top },
        new() { Name = "Giving QR", Meta = "Bottom right · audience", Mark = "QR", MarkColor = Color.FromArgb(255, 0x11, 0x11, 0x11), Fill = Solid(0xf5f5f5), W = 22, H = 22, Place = new(0, 0, 12, 12), HAlign = HorizontalAlignment.Right, VAlign = VerticalAlignment.Bottom },
        new() { Name = "Sermon title bar", Meta = "Bottom · stream only", Mark = "Grace Upon Grace", Fill = Solid(0x0f766e), W = 120, H = 14, Place = new(0, 0, 0, 10), HAlign = HorizontalAlignment.Center, VAlign = VerticalAlignment.Bottom },
        new() { Name = "Lyrics backdrop", Meta = "Full frame · 40% black", Mark = "", Fill = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), W = 144, H = 74, Place = new(0), HAlign = HorizontalAlignment.Center, VAlign = VerticalAlignment.Center },
        new() { Name = "Speaker name", Meta = "Lower third · stream only", Mark = "Pastor Dan Reyes", Fill = Solid(0x7c3aed), W = 70, H = 14, Place = new(12, 0, 0, 22), HAlign = HorizontalAlignment.Left, VAlign = VerticalAlignment.Bottom },
    ];

}
