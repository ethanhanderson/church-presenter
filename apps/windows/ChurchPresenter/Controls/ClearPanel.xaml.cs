using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The clear buttons of the Show page: one for each <see cref="LayerFamily"/>, Clear all, and Undo. A click clears what is not locked. The
/// menu of a held button has the rest: each layer with its lock, the clear groups, the audio inputs, the output history and the set-up.
/// Ensures: the buttons are the same, and in the same place, with any number of layers and groups. Only a column with room for all six in one
/// row, which the user makes, changes their places. The words are all to the left of their icons, or all under them.
/// </summary>
public sealed partial class ClearPanel : UserControl
{
    const string LockGlyph = "\uE72E", UnlockGlyph = "\uE785";
    /// <summary>More groups than this stand in two columns, so the menu stays short enough to reach each one.</summary>
    const int OneColumn = 5;
    /// <summary>From this width, a small button has room for the longest word, "Graphics", beside its icon.</summary>
    const double WordsBeside = 356;
    /// <summary>From this width, that is also so with the six buttons in one row.</summary>
    const double OneRow = 632;

    sealed record Key(LayerFamily Family, Button Button, FontIcon Icon, string Glyph);

    readonly LiveState _live = LiveState.Current;
    readonly Key[] _keys;

    public ClearPanel()
    {
        InitializeComponent();
        PutInRows(false);
        PutWords(false);
        Ui.WhenWide(this, OneRow, PutInRows);
        Ui.WhenWide(this, WordsBeside, PutWords);
        _keys =
        [
            new(LayerFamily.Slides, SlidesKey, SlidesIcon, "\uE8A5"), new(LayerFamily.Media, MediaKey, MediaIcon, "\uE714"),
            new(LayerFamily.Graphics, GraphicsKey, GraphicsIcon, "\uE81E"), new(LayerFamily.Audio, AudioKey, AudioIcon, "\uE767"),
        ];
        foreach (var k in _keys)
            _ = new HoldMenu(k.Button, () => _live.ClearFamily(k.Family), m => FillFamily(m, k), k.Family == LayerFamily.Slides ? FlyoutPlacementMode.BottomEdgeAlignedLeft : FlyoutPlacementMode.BottomEdgeAlignedRight);
        _ = new HoldMenu(AllKey, _live.ClearAll, FillAll);
        _ = new HoldMenu(UndoKey, _live.Undo, FillUndo, FlyoutPlacementMode.BottomEdgeAlignedRight);
        Loaded += (_, _) => { _live.OutputChanged += Update; Shortcuts.Changed += Update; _live.Layers.CollectionChanged += OnLayers; Update(); };
        Unloaded += (_, _) => { _live.OutputChanged -= Update; Shortcuts.Changed -= Update; _live.Layers.CollectionChanged -= OnLayers; };
    }

    /// <summary>Slides and Clear all are the large ones: twice as wide as the others, or half as wide again in one row.</summary>
    void PutInRows(bool one)
    {
        Keys.ColumnDefinitions.Clear();
        Keys.RowDefinitions.Clear();
        for (int i = 0; i < (one ? 6 : 3); i++) Keys.ColumnDefinitions.Add(new() { Width = new(i % 3 > 0 ? 1 : one ? 1.5 : 2, GridUnitType.Star) });
        for (int i = 0; i < (one ? 1 : 2); i++) Keys.RowDefinitions.Add(new() { Height = GridLength.Auto });
        foreach (var (key, row, column) in new[] { (SlidesKey, 0, 0), (MediaKey, 0, 1), (GraphicsKey, 0, 2), (AllKey, 1, 0), (AudioKey, 1, 1), (UndoKey, 1, 2) })
        {
            Grid.SetRow(key, one ? 0 : row);
            Grid.SetColumn(key, one ? row * 3 + column : column);
        }
    }

    /// <summary>Puts the word of each button to the left of its icon, or under it. It is always the same in all six.</summary>
    void PutWords(bool beside)
    {
        foreach (var face in Keys.Children.OfType<Button>().Select(b => (StackPanel)b.Content))
        {
            face.Orientation = beside ? Orientation.Horizontal : Orientation.Vertical;
            face.Spacing = beside ? 6 : 3;
            if (face.Children[0] is TextBlock != beside) face.Children.Move(0, 1);
        }
    }

    void OnLayers(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => DispatcherQueue.Post(Update);

    void Update()
    {
        foreach (var k in _keys)
        {
            var on = _live.OnAir(k.Family);
            var style = (Style)Keys.Resources[on.Count > 0 ? "LitKeyStyle" : "KeyStyle"];
            if (k.Button.Style != style) k.Button.Style = style;
            k.Icon.Glyph = on.Any(l => l.IsLocked) ? LockGlyph : k.Glyph;
            var name = k.Family.ToString().ToLowerInvariant();
            ToolTipService.SetToolTip(k.Button, on.Count == 0 ? $"Clear {name}: nothing is on" : $"Clear {name}\n{string.Join("\n", on.Select(Line))}");
            AutomationProperties.SetName(k.Button, $"Clear {name}, {(on.Count == 0 ? "nothing is on" : string.Join(", ", on.Select(l => $"{l.Name}: {l.Content}{(l.IsLocked ? ", locked" : "")}")))}");
        }
        bool clears = _live.Layers.Any(l => l.IsOn && !l.IsLocked) || _live.Macros.Any(m => m.IsRunning);
        VisualStateManager.GoToState(this, clears ? "CanClear" : "NothingToClear", false);
        VisualStateManager.GoToState(this, _live.CanUndo ? "CanUndo" : "NothingToUndo", false);
        int live = _live.Layers.Count(l => l.IsOn);
        ToolTipService.SetToolTip(AllKey, $"{Shortcuts.Tip("Clear all layers", "ClearAll")}. Locked layers stay.");
        AutomationProperties.SetName(AllKey, live == 0 ? "Clear all, nothing is on" : $"Clear all, {live} {(live == 1 ? "layer is" : "layers are")} on");
        ToolTipService.SetToolTip(UndoKey, _live.CanUndo ? "Undo clear: what the last clear took away comes back" : "Undo clear: nothing to undo");
        AutomationProperties.SetName(UndoKey, _live.CanUndo ? "Undo clear" : "Undo clear, nothing to undo");
    }

    /// <summary>A layer in the tooltip of its button: its own key clears only this one.</summary>
    static string Line(Layer l) => $"{l.Name}{(l.Shortcut.Length > 0 ? $" ({l.Shortcut})" : "")}: {l.Content}{(l.IsLocked ? " (locked, stays)" : "")}";

    // ---- The menus ----

    void FillFamily(HoldMenu menu, Key k)
    {
        var on = _live.OnAir(k.Family);
        // A layer that is off can have a lock, and a cue that waits for the end of it.
        var shown = _live.Layers.Where(l => l.Family == k.Family && (l.IsOn || l.IsLocked)).ToList();
        foreach (var l in shown) AddLayer(menu, l);
        if (shown.Count == 0) menu.Add("\uE8FB", "Nothing is on", () => { }, enabled: false);
        var held = _live.Layers.Where(l => l.Family == k.Family && l.Held is not null).ToList();
        if (held.Count > 0) menu.Line();
        foreach (var l in held)
        {
            menu.Add("\uE768", $"Play {l.Held!.Title}", () => _live.PlayHeld(l.Key), $"The lock of {l.Name} held it back", id: $"PlayHeld_{l.Key}");
            menu.Add("\uE711", $"Forget {l.Held.Title}", () => _live.DropHeld(l.Key), id: $"DropHeld_{l.Key}");
        }
        var loops = _live.Backgrounds().Where(t => on.Any(l => l.Key == t.LayerKey)).ToList();
        if (loops.Count > 0) menu.Line();
        foreach (var t in loops)
        {
            menu.Add(t.IsPlaying ? "\uE769" : "\uE768", $"{(t.IsPlaying ? "Pause" : "Play")} {t.Title}", () => t.IsPlaying = !t.IsPlaying, id: $"PauseLoop_{t.LayerKey}");
            menu.Add("\uE8ED", loops.Count > 1 ? $"Stop {t.Title} at its end" : "Stop at the end", () => { t.AtEnd = EndAction.Hold; _live.NotifyOutput(); }, id: $"EndLoop_{t.LayerKey}");
        }
        if (k.Family == LayerFamily.Audio && AudioInputs.All.Count > 0)
        {
            menu.Line();
            var heard = _live.HeardInputs();
            bool live = heard.Any(a => !a.IsMuted);
            if (heard.Count > 0) menu.Add(live ? "\uF781" : "\uE720", $"{(live ? "Mute" : "Unmute")} {(heard.Count == 1 ? heard[0].Name : $"{heard.Count} audio inputs")}", () => _live.MuteHeardInputs(live), id: "MuteInputs");
            menu.Add("\uE720", "Audio inputs…", () => menu.Then(InputsFlyout, Keys), id: "AudioInputs");
        }
        menu.Line();
        menu.Add("\uE70F", "Edit layers…", () => menu.Then(LayersFlyout, Keys), id: "EditLayers");
    }

    /// <summary>The row of a layer clears it also when it is locked, because the operator asks for exactly this one. Its lock is at the end of the row.</summary>
    void AddLayer(HoldMenu menu, Layer l)
    {
        var place = menu.Put(new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto } } });
        bool hidden = l.IsOn && _live.PreviewScreen.Hides.Contains(l.Key);
        menu.Add(l.Glyph, $"Clear {l.Name}", () => _live.Clear(l.Key), !l.IsOn ? "Nothing is on" : hidden ? $"{l.Content} · not on {_live.PreviewScreen.Name}" : l.Content, l.IsOn, $"Clear_{l.Key}", () => new[] { l.Key }, place);
        if (!l.CanLock) return;
        var icon = new FontIcon { FontSize = 16 };
        var lockKey = new ToggleButton { Content = icon, Style = (Style)Application.Current.Resources["BarToggleStyle"], Margin = new(4, 0, 0, 0), Padding = new(0), VerticalAlignment = VerticalAlignment.Center };
        void Show()
        {
            lockKey.IsChecked = l.IsLocked;
            icon.Glyph = l.IsLocked ? LockGlyph : UnlockGlyph;
            ToolTipService.SetToolTip(lockKey, l.IsLocked ? $"Unlock {l.Name}" : $"Lock {l.Name}: clears, macros and slides leave it alone");
        }
        Show();
        AutomationProperties.SetName(lockKey, $"Lock {l.Name}");
        AutomationProperties.SetAutomationId(lockKey, $"Lock_{l.Key}");
        lockKey.Click += (_, _) =>
        {
            _live.SetLocked(l.Key, !l.IsLocked);
            Show();
        };
        Grid.SetColumn(lockKey, 1);
        place.Children.Add(lockKey);
    }

    void FillAll(HoldMenu menu)
    {
        bool two = _live.ClearGroups.Count > OneColumn;
        var place = menu.Put(new Grid { ColumnDefinitions = { new(), new() { Width = two ? new(1, GridUnitType.Star) : new(0) } } });
        foreach (var (g, i) in _live.ClearGroups.Select((g, i) => (g, i)))
        {
            IEnumerable<string> Clears() => _live.WouldClear(l => g.Keys.Contains(l.Key));
            var row = menu.Add(g.Glyph, g.Name, () => _live.ClearGroupLayers(g), enabled: Clears().Any(), id: $"Group_{g.Name}", clears: Clears, to: place);
            var members = _live.Layers.Where(l => g.Keys.Contains(l.Key)).Select(l => l.Name).ToList();
            ToolTipService.SetToolTip(row, $"{g.Name}: {(members.Count == 0 ? "no layers yet" : string.Join(", ", members))}");
            if (two && i % 2 == 1) Grid.SetColumn(row, 1);
            int at = two ? i / 2 : i;
            if (place.RowDefinitions.Count <= at) place.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Grid.SetRow(row, at);
        }
        if (_live.Layers.Any(l => l.IsOn && l.IsLocked))
        {
            menu.Line();
            menu.Add(UnlockGlyph, "All, and the locked layers", () => _live.ClearAll(andLocked: true), id: "ClearLocked", clears: () => _live.Layers.Where(l => l.IsOn).Select(l => l.Key));
        }
        menu.Line();
        menu.Add("\uE70F", "Edit clear groups…", () => menu.Then(new Flyout { Content = new ClearGroupsEditor { Width = 380 }, Placement = FlyoutPlacementMode.LeftEdgeAlignedTop }, Keys), id: "EditClearGroups");
    }

    void FillUndo(HoldMenu menu)
    {
        // The first entry is what the screens show now.
        foreach (var entry in _live.History.Skip(1).Take(3))
            menu.Add(entry.Glyph, entry.Summary, () => GoBack(entry), $"Go back to {entry.TimeText}");
        menu.Line();
        menu.Add("\uE81C", "Output history…", () => menu.Then(HistoryFlyout, Keys), id: "OutputHistory");
    }

    void GoBack(HistoryEntry entry)
    {
        _live.Restore(entry);
        _live.Announce($"Back to {entry.TimeText}");
    }

    // ---- Output history ----
    void OnHistoryOpening(object? sender, object e)
    {
        HistoryList.ItemsSource = _live.History;
        HistoryList.SelectedIndex = _live.History.Count > 1 ? 1 : 0;
        HistoryPreview.Screen = _live.PreviewScreen;
    }

    void OnHistorySelected(object sender, SelectionChangedEventArgs e)
    {
        var entry = HistoryList.SelectedItem as HistoryEntry;
        HistoryPreview.Snapshot = entry?.After;
        HistoryRestore.IsEnabled = entry is not null && HistoryList.SelectedIndex > 0;
        HistoryUndoMacro.Visibility = Ui.Vis(entry?.IsMacro == true);
        var changes = entry is null ? [] : entry.After.ChangesFrom(_live.Snapshot(), _live.Layers);
        HistoryChanges.Text = entry is null ? "" : HistoryList.SelectedIndex == 0 ? "This is what the screens show now." : changes.Count == 0 ? "Same as now." : "Going back changes:\n" + string.Join("\n", changes);
    }

    void OnHistoryRestore(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not HistoryEntry entry) return;
        HistoryFlyout.Hide();
        GoBack(entry);
    }

    void OnHistoryUndoMacro(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not HistoryEntry entry) return;
        _live.UndoMacro(entry);
        HistoryFlyout.Hide();
        _live.Announce($"Undid {entry.Summary}");
    }
}
