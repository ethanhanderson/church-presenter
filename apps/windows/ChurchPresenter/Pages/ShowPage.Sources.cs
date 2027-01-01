using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages;

// ---- Item models for the source panes, the media bin and props ----

public sealed class BinFolder
{
    /// <summary>The library folder; null for "All".</summary>
    public StoredFolder? Folder { get; init; }
    public bool IsAudio { get; init; }
    public string Name => Folder?.Name ?? "All";
    public string Glyph => Folder is null ? "\uE8A9" : "\uE8B7";
    public int Count { get; init; }
    public string CountText => Count.ToString();
    /// <summary>A list item without a name reads out as its type, so screen readers get the folder and its count.</summary>
    public override string ToString() => $"{Name}, {Count}";
    public bool Holds(BinItem i) => i.IsAudio == IsAudio && (Folder is null || i.FolderId == Folder.Id);
    public bool IsSame(BinFolder other) => IsAudio == other.IsAudio && Folder?.Id == other.Folder?.Id;
}

public sealed class BinSection : List<BinFolder>
{
    public BinSection(string name, IEnumerable<BinFolder> folders) : base(folders) => Name = name;
    public string Name { get; }
    /// <summary>A screen reader takes the name of a group from here.</summary>
    public override string ToString() => Name;
}

public sealed partial class ShowPage
{
    List<BinFolder> _mediaFolders = [];
    List<BinFolder> _audioFolders = [];

    void InitSources()
    {
        BuildBinFolders();
        SetMediaPane(true);

        // Arrow keys select in these lists (the overlay, not a focus rectangle); a click or Enter cues.
        _mediaSel = new CueSelection(MediaGrid, i => BinMenu.Delete(MediaGrid, (BinItem)i));
        _audioSel = new CueSelection(AudioGrid, i => BinMenu.Delete(AudioGrid, (BinItem)i));
        _propSel = new CueSelection(PanelProps);
        foreach (var list in new UIElement[] { MediaGrid, AudioGrid, PanelProps })
            list.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) => _cuePressMods = e.KeyModifiers), true);
    }

    /// <summary>Fills the folder list from the library and keeps the open folder open.</summary>
    void BuildBinFolders()
    {
        var open = BinFolders.SelectedItem as BinFolder;
        List<BinFolder> Of(FolderKind kind)
        {
            bool audio = kind == FolderKind.Audio;
            return [.. Library.FoldersOf(kind).Prepend(null).Select(f =>
                new BinFolder { Folder = f, IsAudio = audio, Count = MediaBin.Items.Count(i => i.IsAudio == audio && (f is null || i.FolderId == f.Id)) })];
        }
        _mediaFolders = Of(FolderKind.Media);
        _audioFolders = Of(FolderKind.Audio);
        _navigating = true;
        BinSource.Source = new List<BinSection> { new("Media", _mediaFolders), new("Audio", _audioFolders) };
        var again = open is null ? null : _mediaFolders.Concat(_audioFolders).FirstOrDefault(f => f.IsSame(open));
        BinFolders.SelectedItem = again ?? _mediaFolders[0];
        // Back and Forward go to folders that are still there.
        for (int i = _binHistory.Count - 1; i >= 0; i--)
        {
            if (_mediaFolders.Concat(_audioFolders).FirstOrDefault(f => f.IsSame(_binHistory[i])) is { } now) _binHistory[i] = now;
            else { _binHistory.RemoveAt(i); if (_binAt >= i) _binAt--; }
        }
        if (_binHistory.Count == 0) { _binHistory.Add(_mediaFolders[0]); _binAt = 0; }
        _binAt = Math.Max(0, _binAt);
        _navigating = false;
        ShowBinFolder();
    }

    /// <summary>The bins fill while the library is read, and there is no open service and no change then. This comes after, from any thread.</summary>
    void OnLibraryStatus() => DispatcherQueue.Post(OnBinsChanged);

    void OnBinsChanged()
    {
        if (AppLibrary.IsReading) return;
        BuildBinFolders();
        ShowProps();
        UpdatePlanButton();
        RefreshSources();
        foreach (var s in _slides.Where(s => s.Slide.Media is not null)) s.Refresh();
    }

    string _shownProps = "";

    /// <summary>Lists the props again when one was added, deleted, moved or renamed. Other changes keep the scroll position.</summary>
    void ShowProps()
    {
        var groups = PropCatalog.Collections.ToList();
        if (PropCollections.ItemsSource is not List<string> had || !had.Skip(1).SequenceEqual(groups))
        {
            var keep = PropCollections.SelectedItem as string;
            _fillingProps = true;
            PropCollections.ItemsSource = new List<string> { AllProps }.Concat(groups).ToList();
            PropCollections.SelectedItem = keep is not null && groups.Contains(keep) ? keep : AllProps;
            PropCollections.Visibility = Vis(groups.Count > 0);
            _fillingProps = false;
        }
        var all = PropCollections.SelectedItem is string name && name != AllProps ? PropCatalog.All.Where(p => p.Collection.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList() : PropCatalog.All.ToList();
        var now = string.Join("\n", all.Select(p => $"{p.Id} {p.Name}"));
        if (now == _shownProps && (PanelProps.ItemsSource as List<PropItem>)?.SequenceEqual(all) == true) return;
        _shownProps = now;
        PanelProps.ItemsSource = all;
    }

    const string AllProps = "All props";
    bool _fillingProps;
    void OnPropCollection(object sender, SelectionChangedEventArgs e) { if (!_fillingProps) ShowProps(); }

    /// <summary>Marks the media and prop cards that are on air.</summary>
    void RefreshSources()
    {
        var media = _live.L("media");
        var audio = _live.L("audio");
        foreach (var i in MediaBin.Items) i.IsLive = i.IsAudio ? audio.IsOn && audio.Content == i.ToCue().Title : media.IsOn && media.Content == i.Name;
        foreach (var p in PropCatalog.All)
        {
            p.IsLive = _live.IsPropOn(p.Name);
            p.ClearsIn = _live.PropClearLeft(p.Name);
        }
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
        ShowBinFolder();
    }

    void ShowBinFolder()
    {
        if (BinFolders.SelectedItem is not BinFolder f) return;
        BinBack.IsEnabled = _binAt > 0;
        BinForward.IsEnabled = _binAt < _binHistory.Count - 1;
        bool audio = f.IsAudio;
        BinCrumbs.ItemsSource = new[] { audio ? "Audio" : "Media", f.Folder is null ? $"All {(audio ? "audio" : "media")}" : f.Name };
        FillBin();
    }

    /// <summary>Shows the open folder through the filter. Audio has no grid sizes, so the view controls apply to media only.</summary>
    void FillBin()
    {
        if (BinFolders.SelectedItem is not BinFolder f || AudioGrid is null) return;
        bool audio = f.IsAudio;
        var q = BinFilter.Text.Trim();
        var items = MediaBin.Items.Where(i => f.Holds(i) && (q.Length == 0 || i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Detail.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        (audio ? AudioGrid : MediaGrid).ItemsSource = items;
        int n = items.Count;
        BinCount.Text = Count(n, audio ? "file" : "item");
        MediaGrid.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        AudioGrid.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        BinViewMode.IsEnabled = BinSizePanel.IsHitTestVisible = !audio;
        BinSizePanel.Opacity = audio ? 0.4 : 1;
        BinEmptyText.Text = q.Length > 0 ? "Nothing matches the filter" : "Nothing here yet. Import files, or drop them here.";
        BinEmptyImport.Visibility = Ui.Vis(q.Length == 0 && MediaBin.CanChange);
        BinEmpty.Visibility = Ui.Vis(n == 0);
        ImportButton.IsEnabled = MediaBin.CanChange && !MediaImport.IsRunning;
        NewBinFolderButton.IsEnabled = MediaBin.CanChange;
        NewShaderButton.IsEnabled = MediaBin.CanChange && !audio;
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
        BinFolders.SelectedItem = (f.IsAudio ? _audioFolders : _mediaFolders)[0];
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
        ShowSizes();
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

    void OnViewOptionsOpening(object? sender, object e) => ContinuousCheck.IsChecked = _live.Continuous;
    void OnContinuousToggled(object sender, RoutedEventArgs e) => _live.Continuous = ContinuousCheck.IsChecked == true;

    void OnMediaInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        bool alt = _cuePressMods.HasFlag(Windows.System.VirtualKeyModifiers.Menu) || Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (args.InvokedItem is BinItem i && !CtrlSelect(i.IsAudio ? _audioSel : _mediaSel, i)) CueBinItem(i, ready: alt);
    }

    /// <summary>Plays a bin item on its layer, replacing what played there. With no file there is nothing to play, so what is on air stays.</summary>
    /// <param name="ready">Alt+click: the first picture shows, and Play in the transport starts it.</param>
    void CueBinItem(BinItem i, bool ready = false)
    {
        if (i.IsMissing) _live.Announce($"{i.Name}: file missing, nothing played");
        else if (!Controls.Ui.IsTwice(i)) _live.Cue(i.Layer, i.ToCue(), ready);
    }

    // ---- Props ----
    void OnPropInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not PropItem p || CtrlSelect(_propSel, p) || Controls.Ui.IsTwice(p)) return;
        _live.ToggleProp(p.Name);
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
        // The page's resource dictionary cannot name elements, so the items are found by position: Show, Show only, Clear after, Collection.
        var PropMenuShow = (MenuFlyoutItem)menu.Items[0];
        var PropMenuOnly = (MenuFlyoutItem)menu.Items[1];
        var PropMenuAuto = (MenuFlyoutSubItem)menu.Items[2];
        var PropMenuGroup = (MenuFlyoutSubItem)menu.Items[3];
        // It says something else than Show only while other props are up.
        PropMenuOnly.Visibility = Vis(_live.PropsOn.Any(n => n != _menuProp.Name));
        PropMenuShow.Text = _menuProp.IsLive ? "Clear" : "Show";
        PropMenuShow.Icon = new FontIcon { Glyph = _menuProp.IsLive ? "\uE894" : "\uE768" };
        PropMenuAuto.Items.Clear();
        void Stay(string text, double seconds, bool atEnd = false)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "PropAuto", IsChecked = _menuProp.ClearsAtEnd == atEnd && (atEnd || _menuProp.AutoClear == seconds) };
            item.Click += (_, _) => { if (_menuProp is { } prop) { _live.SetPropAutoClear(prop.Name, seconds, atEnd); RefreshSources(); } };
            PropMenuAuto.Items.Add(item);
        }
        foreach (var (text, seconds) in AutoClearChoices) Stay(text, seconds);
        // A time that was typed in the editor.
        if (_menuProp.AutoClear > 0 && AutoClearChoices.All(c => c.Seconds != _menuProp.AutoClear)) Stay(PropItem.Span(_menuProp.AutoClear), _menuProp.AutoClear);
        if (_menuProp.ClearsAtEnd || _menuProp.VideoSeconds > 0) Stay("When its video ends", 0, atEnd: true);
        PropMenuGroup.Items.Clear();
        var groups = PropCatalog.Collections.ToList();
        PropMenuGroup.Visibility = Vis(groups.Count > 0);
        foreach (var name in groups.Prepend(""))
        {
            var item = new RadioMenuFlyoutItem { Text = name.Length > 0 ? name : "None", GroupName = "PropGroup", IsChecked = _menuProp.Collection.Equals(name, StringComparison.CurrentCultureIgnoreCase) };
            item.Click += (_, _) => { if (_menuProp is { } prop && prop.Collection is var was) ContentLists.Edit("Change prop collection", prop, () => prop.Collection = name, () => prop.Collection = was); };
            PropMenuGroup.Items.Add(item);
        }
    }

    void OnPropMenuOnly(object sender, RoutedEventArgs e) { if (_menuProp is { } p) _live.ShowProp(p.Name, alone: true); }
    void OnPropMenuEdit(object sender, RoutedEventArgs e) { if (_menuProp is { } p) EditPage.Open(p); }

    void OnPropMenuShow(object sender, RoutedEventArgs e)
    {
        if (_menuProp is { } p) _live.ToggleProp(p.Name);
    }
}
