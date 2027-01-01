using System.Collections.ObjectModel;
using System.Collections.Specialized;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>One playlist song, with whether it is on the audio layer now and whether it loops in this playlist.</summary>
public sealed class PlaylistRow : Observable, ISelectable
{
    bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    public PlaylistRow(string name, string number, string length, bool loop, bool first, bool last)
    { Name = name; Number = number; Length = length; _loop = loop; CanMoveUp = !first; CanMoveDown = !last; CanListen = MediaBin.Find(name) is { } item && Rendering.PreviewSound.CanPlay(item); }
    public string Name { get; }
    public string Number { get; }
    public string Length { get; }
    public bool CanMoveUp { get; }
    public bool CanMoveDown { get; }
    bool _playing, _loop;
    public bool IsPlaying { get => _playing; set { if (Set(ref _playing, value)) { Raise(nameof(StateName)); Raise(nameof(Tip)); } } }
    public bool IsLoop => _loop;
    public string StateName => $"{Name}, {Length}{(IsLoop ? ", loops" : "")}{(IsPlaying ? ", playing" : "")}";
    /// <summary>The file is there, so the headphones can play it.</summary>
    public bool CanListen { get; }
    public string Tip => IsPlaying ? $"{Name} is playing. Click to start it again." : $"Play {Name}";
}

/// <summary>
/// The show controls' audio panel: a playlist picker with new and delete, add audio, a filter, shuffle, play-through,
/// the crossfade length, and the songs of the chosen playlist. The player plays and pauses; this panel chooses
/// what plays. Ensures: the filter changes only what the list shows; play-through, removal and moves use the whole playlist.
/// </summary>
public sealed partial class AudioPanel : UserControl
{
    public LiveState Live => LiveState.Current;
    public ObservableCollection<PlaylistRow> Rows { get; } = [];
    AudioPlaylist? _list;

    readonly CueSelection _sel;

    public AudioPanel()
    {
        InitializeComponent();
        Ui.WhenWide(Tools, 520, wide =>
        {
            Beside.Width = new(wide ? 1 : 0, GridUnitType.Star);
            Grid.SetRow(Finds, wide ? 0 : 1);
            Grid.SetColumn(Finds, wide ? 1 : 0);
            Finds.Margin = wide ? new(8, 0, 0, 0) : new(0, 8, 0, 0);
        });
        _sel = new CueSelection(PlaylistView, item => Remove((PlaylistRow)item));
        PlaylistView.ContextFlyout = UndoMenu.Background(Scope);
        Loaded += (_, _) =>
        {
            AudioSetup.Current.PropertyChanged += OnSetupChanged;
            ShowFade();
            Live.OutputChanged += Refresh;
            Live.Playlists.CollectionChanged += OnListsChanged;
            Pick(_list is not null && Live.Playlists.Contains(_list) ? _list : Live.Playlists.FirstOrDefault());
        };
        Unloaded += (_, _) =>
        {
            AudioSetup.Current.PropertyChanged -= OnSetupChanged;
            Live.OutputChanged -= Refresh;
            Live.Playlists.CollectionChanged -= OnListsChanged;
            Watch(null);
        };
    }

    /// <summary>A scenario load replaces the playlists; keep the same playlist by name when it comes back.</summary>
    void OnListsChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Pick(Live.Playlists.FirstOrDefault(p => p.Name == _list?.Name) ?? Live.Playlists.FirstOrDefault());

    void Pick(AudioPlaylist? list)
    {
        Watch(list);
        if (PlaylistBox.SelectedItem != list) PlaylistBox.SelectedItem = list;
        BuildRows();
    }

    void Watch(AudioPlaylist? list)
    {
        if (_list is not null) { _list.Tracks.CollectionChanged -= OnTracksChanged; _list.PropertyChanged -= OnListPropertyChanged; }
        _list = list;
        if (_list is not null) { _list.Tracks.CollectionChanged += OnTracksChanged; _list.PropertyChanged += OnListPropertyChanged; }
    }

    void OnPlaylistChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PlaylistBox.SelectedItem is AudioPlaylist p && p != _list) Pick(p);
    }

    void OnTracksChanged(object? sender, NotifyCollectionChangedEventArgs e) => BuildRows();
    void OnListPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => BuildRows();

    void Refresh() { foreach (var r in Rows) r.IsPlaying = IsOnAir(r.Name); }

    bool IsOnAir(string name) => Live.L("audio") is { IsOn: true } l && l.Content == name;

    string Filter => FilterBox.Text.Trim();

    /// <summary>
    /// The rows for the songs that match the filter. A row keeps its number in the whole playlist, and moves are off
    /// while a filter hides songs, because "up" would jump over songs the operator cannot see.
    /// </summary>
    void BuildRows()
    {
        var selected = (_sel.Current as PlaylistRow)?.Name;
        _sel.Select(null);
        Rows.Clear();
        AddButton.IsEnabled = _list is not null;
        if (_list is not null)
        {
            var q = Filter;
            bool filtered = q.Length > 0;
            for (int i = 0; i < _list.Tracks.Count; i++)
            {
                var name = _list.Tracks[i];
                if (filtered && !name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                var seconds = SourceCatalog.Find(name)?.Cue.Duration ?? 0;
                Rows.Add(new PlaylistRow(name, (i + 1).ToString(), $"{(int)seconds / 60}:{(int)seconds % 60:00}", _list.Loops(name),
                    filtered || i == 0, filtered || i == _list.Tracks.Count - 1) { IsPlaying = IsOnAir(name) });
            }
        }
        ShowEmpty();
        if (selected is not null) _sel.Select(Rows.FirstOrDefault(r => r.Name == selected));
    }

    enum EmptyAction { None, NewList, AddAudio, ClearFilter }
    EmptyAction _empty;

    void ShowEmpty()
    {
        (_empty, EmptyText.Text, EmptyButton.Content) = (_list, Rows.Count) switch
        {
            (null, _) => (EmptyAction.NewList, "No playlists", "New playlist"),
            (_, > 0) => (EmptyAction.None, "", ""),
            ({ Tracks.Count: 0 } l, _) => (EmptyAction.AddAudio, $"{l.Name} has no songs", "Add audio"),
            _ => (EmptyAction.ClearFilter, $"No songs match “{Filter}”", "Clear filter"),
        };
        EmptyPanel.Visibility = Ui.Vis(_empty != EmptyAction.None);
        PlaylistView.Visibility = Ui.Hide(_empty != EmptyAction.None);
    }

    void OnEmptyAction(object sender, RoutedEventArgs e)
    {
        switch (_empty)
        {
            case EmptyAction.NewList: OnNewList(sender, e); break;
            case EmptyAction.AddAudio: AddMenu.ShowAt(EmptyButton); break;
            case EmptyAction.ClearFilter: FilterBox.Text = ""; break;
        }
    }

    void OnFilterChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => BuildRows();

    // ---- Add audio ----

    /// <summary>Every song in the audio bin. One already in the playlist shows checked and cannot be added twice.</summary>
    void OnAddMenuOpening(object? sender, object e)
    {
        AddMenu.Items.Clear();
        if (_list is not { } list) return;
        foreach (var entry in SourceCatalog.All.Where(x => x.Layer == "audio"))
        {
            var name = entry.Name;
            bool inList = list.Tracks.Contains(name);
            var item = new ToggleMenuFlyoutItem { Text = name, IsChecked = inList, IsEnabled = !inList && !entry.Missing };
            if (entry.Missing) item.Text = $"{name} (missing)";
            item.Click += (_, _) => { if (!list.Tracks.Contains(name)) list.Tracks.Add(name); };
            AddMenu.Items.Add(item);
        }
        if (AddMenu.Items.Count == 0) AddMenu.Items.Add(new MenuFlyoutItem { Text = "The audio bin is empty", IsEnabled = false });
    }

    // ---- New and delete playlist ----

    void OnListMenuOpening(object? sender, object e)
    {
        DeleteListItem.IsEnabled = RenameListItem.IsEnabled = _list is not null;
        DeleteListItem.Text = _list is null ? "Delete playlist" : $"Delete {_list.Name}";
        UndoMenu.Fill(ListMenu, ListScope);
    }

    /// <summary>Renames the shown playlist. Macros that play it follow.</summary>
    void OnRenameList(object sender, RoutedEventArgs e)
    {
        if (_list is { } list) Ask.Name(PlaylistBox, "Name", list.Name, "Rename", name => ContentLists.Rename(list, name));
    }

    void OnNewList(object sender, RoutedEventArgs e) => FlyoutBase.ShowAttachedFlyout(PlaylistBox);

    void OnNewListOpened(object? sender, object e)
    {
        NewListName.Text = "";
        NewListName.Focus(FocusState.Programmatic);
    }

    void OnNewListKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        OnCreateList(sender, e);
        e.Handled = true;
    }

    /// <summary>Makes an empty playlist under a free name and shows it, so the next step, Add audio, is right there.</summary>
    void OnCreateList(object sender, RoutedEventArgs e)
    {
        var name = NewListName.Text.Trim();
        if (name.Length == 0) name = "Playlist";
        var unique = name;
        for (int n = 2; Live.Playlists.Any(p => p.Name == unique); n++) unique = $"{name} {n}";
        var list = new AudioPlaylist(unique);
        Live.Playlists.Add(list);
        NewListFlyout.Hide();
        FilterBox.Text = "";
        Pick(list);
    }

    void OnCancelList(object sender, RoutedEventArgs e) => NewListFlyout.Hide();

    const string ListScope = "playlists";

    /// <summary>Deletes the shown playlist; its songs stay in the audio bin. Ctrl+Z or the options menu brings it back in its place.</summary>
    void OnDeleteList(object sender, RoutedEventArgs e)
    {
        if (_list is { } list) Ask.Delete(PlaylistBox, list, () => RemoveList(list));
    }

    void RemoveList(AudioPlaylist list)
    {
        int at = Live.Playlists.IndexOf(list);
        if (at < 0) return;
        Live.Playlists.RemoveAt(at);
        Trash.Push(ListScope, $"playlist {list.Name}", () =>
        {
            if (Live.Playlists.Contains(list)) return;
            Live.Playlists.Insert(Trash.At(at, Live.Playlists.Count), list);
            // An insert before the shown playlist makes the playlist box fix its own selection afterwards; pick once that is done.
            DispatcherQueue.Post(() => Pick(list));
        }, list.Id);
    }

    // ---- Crossfade ----

    void OnSetupChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudioSetup.TransitionSeconds)) ShowFade();
    }

    bool _fading;

    void ShowFade()
    {
        var s = AudioSetup.Current.TransitionSeconds;
        FadeText.Text = $"{s:0.0}s";
        ToolTipService.SetToolTip(FadeButton, $"Crossfade: {s:0.0} seconds");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FadeButton, $"Crossfade, {s:0.0} seconds");
        _fading = true;
        FadeSlider.Value = s;
        _fading = false;
    }

    void OnFadeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (!_fading) AudioSetup.Current.TransitionSeconds = e.NewValue;
    }

    const string Scope = "playlist";

    /// <summary>Takes the song out of this playlist; the song stays in the audio bin. Ctrl+Z or the menu puts it back in its place.</summary>
    void Remove(PlaylistRow r)
    {
        if (_list is not { } list) return;
        int at = list.Tracks.IndexOf(r.Name);
        if (at < 0) return;
        list.Tracks.RemoveAt(at);
        var name = r.Name;
        Trash.Push(Scope, $"{name} from {list.Name}", () => { if (!list.Tracks.Contains(name)) list.Tracks.Insert(Trash.At(at, list.Tracks.Count), name); });
    }

    void OnRowMenuOpening(object? sender, object e) { if (sender is MenuFlyout m) UndoMenu.Fill(m, Scope); }

    static PlaylistRow? Row(object sender) => (sender as FrameworkElement)?.Tag as PlaylistRow;

    void Play(PlaylistRow r) { if (_list is not null) Live.CueTrack(_list, r.Name); }

    void OnPlaylistClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not PlaylistRow r) return;
        if (CueSelection.CtrlDown()) _sel.Toggle(r); else if (!Ui.IsTwice(r.Name)) Play(r);
    }
    void OnRowPlay(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) Play(r); }
    void OnRowListen(object sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } r && MediaBin.Find(r.Name) is { } item) ListenPanel.Open(PlaylistView.ContainerFromItem(r) as FrameworkElement ?? PlaylistView, item);
    }
    void OnRowLoop(object sender, RoutedEventArgs e) { if (Row(sender) is { } r && sender is ToggleMenuFlyoutItem t) _list?.SetLoops(r.Name, t.IsChecked); }
    void OnRowUp(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) _list?.Move(r.Name, -1); }
    void OnRowDown(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) _list?.Move(r.Name, 1); }
    void OnRowRemove(object sender, RoutedEventArgs e) { if (Row(sender) is { } r) Remove(r); }
}
