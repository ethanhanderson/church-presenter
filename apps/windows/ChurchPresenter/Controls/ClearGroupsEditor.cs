using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// Edits the clear groups: name, icon, member layers, and whether new layers join. The same editor opens from the
/// clear panel's right-click menu and sits in Settings, so there is one way to do it. Every edit goes straight to the
/// live state, and the clear panel redraws its group buttons at once.
/// </summary>
public sealed partial class ClearGroupsEditor : UserControl
{
    readonly LiveState _live = LiveState.Current;
    readonly StackPanel _list = new() { Spacing = 8 };

    /// <summary>A group to scroll to and put the cursor in, as when the operator picks "Edit" on one group's button.</summary>
    public ClearGroup? FocusGroup { get; set; }
    public bool ShowTitle { get; set; } = true;
    /// <summary>Show only <see cref="FocusGroup"/>: opened from one group's button, the operator came to edit that one.</summary>
    public bool OnlyFocus { get; set; }

    public ClearGroupsEditor()
    {
        Loaded += (_, _) => { Build(); _live.ClearGroupsChanged += OnChanged; };
        Unloaded += (_, _) => _live.ClearGroupsChanged -= OnChanged;
    }

    // A click in a card already shows its own state: a rebuild would only move the keyboard focus away.
    bool _own;
    void Own(string name, Action redo, Action undo)
    {
        _own = true;
        try { _live.EditClearGroups(name, redo, undo); }
        finally { _own = false; }
    }

    /// <summary>An undo or another editor changed the groups.</summary>
    void OnChanged() { if (!_own) Rebuild(); }

    static Style Res(string key) => (Style)Application.Current.Resources[key];

    void Build()
    {
        var root = new StackPanel { Spacing = 12 };
        if (ShowTitle)
        {
            var head = new StackPanel { Spacing = 2 };
            head.Children.Add(new TextBlock { Text = OnlyFocus ? "Clear group" : "Clear groups", Style = Res("BodyStrongTextBlockStyle") });
            head.Children.Add(new TextBlock { Text = "Each group is a button beside Clear all. One click clears its layers; locked layers stay.", Style = Res("SecondaryCaptionTextStyle"), TextWrapping = TextWrapping.Wrap });
            root.Children.Add(head);
        }
        root.Children.Add(_list);
        var add = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new FontIcon { Glyph = "", FontSize = 14 }, new TextBlock { Text = "Add group" } } } };
        AutomationProperties.SetAutomationId(add, "AddClearGroup");
        add.Click += (_, _) => { FocusGroup = _live.AddClearGroup(); Rebuild(); };
        if (!OnlyFocus) root.Children.Add(add);
        Content = root;
        Rebuild();
    }

    void Rebuild()
    {
        _list.Children.Clear();
        if (_live.ClearGroups.Count == 0)
            _list.Children.Add(new TextBlock { Text = "No groups. Clear all is still there.", Style = Res("SecondaryCaptionTextStyle") });
        for (int i = 0; i < _live.ClearGroups.Count; i++)
            if (!OnlyFocus || _live.ClearGroups[i] == FocusGroup) _list.Children.Add(GroupCard(_live.ClearGroups[i], i));
        if (OnlyFocus && !_live.ClearGroups.Contains(FocusGroup!))
            _list.Children.Add(new TextBlock { Text = "Group removed.", Style = Res("SecondaryCaptionTextStyle") });
    }

    FrameworkElement GroupCard(ClearGroup g, int index)
    {
        var card = new Border { Style = (Style)Application.Current.Resources["CardBorderStyle"], Padding = new Thickness(12) };
        var body = new StackPanel { Spacing = 8 };

        // Icon, name, then order and remove.
        var top = new Grid { ColumnSpacing = 8 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new FontIcon { Glyph = g.Glyph, FontSize = 16 };
        var pick = new Button { Width = 36, Height = 32, Padding = new Thickness(0), Content = icon, Flyout = GlyphPicker(g, icon) };
        ToolTipService.SetToolTip(pick, "Choose the icon");
        AutomationProperties.SetName(pick, $"Icon for {g.Name}");
        var name = new TextBox { Text = g.Name, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(name, "Group name");
        void Rename()
        {
            _own = true;
            try { _live.RenameClearGroup(g, name.Text); }
            finally { _own = false; }
            name.Text = g.Name;
        }
        name.LostFocus += (_, _) => Rename();
        name.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) Rename();
            else if (e.Key == Windows.System.VirtualKey.Escape && name.Text != g.Name) name.Text = g.Name;
            else return;
            e.Handled = true;
        };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        tools.Children.Add(Tool("", "Move up", index > 0, () => Move(index, index - 1)));
        tools.Children.Add(Tool("", "Move down", index < _live.ClearGroups.Count - 1, () => Move(index, index + 1)));
        tools.Children.Add(Tool("", "Remove group", true, () => _live.RemoveClearGroup(g)));
        Grid.SetColumn(name, 1);
        Grid.SetColumn(tools, 2);
        top.Children.Add(pick);
        top.Children.Add(name);
        top.Children.Add(tools);
        body.Children.Add(top);

        // Member layers as toggle chips, in stack order: checked means this group clears it.
        var chips = new FlowPanel { Spacing = 4 };
        foreach (var l in _live.Layers)
        {
            var key = l.Key;
            var chip = new ToggleButton
            {
                IsChecked = g.Keys.Contains(key), Height = 32, Padding = new Thickness(8, 0, 10, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new FontIcon { Glyph = l.Glyph, FontSize = 14 }, new TextBlock { Text = l.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center } } },
            };
            AutomationProperties.SetName(chip, $"{l.Name} in {g.Name}");
            chip.Click += (_, _) =>
            {
                void Put(bool on) { if (!on) g.Keys.Remove(key); else if (!g.Keys.Contains(key)) g.Keys.Add(key); }
                bool now = chip.IsChecked == true;
                Own($"Layers of {g.Name}", () => Put(now), () => Put(!now));
            };
            chips.Children.Add(chip);
        }
        body.Children.Add(chips);

        var takesNew = new CheckBox { Content = "Add new visual layers to this group", IsChecked = g.TakesNewLayers };
        takesNew.Click += (_, _) => { bool now = takesNew.IsChecked == true; Own($"Layers of {g.Name}", () => g.TakesNewLayers = now, () => g.TakesNewLayers = !now); };
        body.Children.Add(takesNew);

        card.Child = body;
        if (g == FocusGroup)
            card.Loaded += (_, _) => { name.Focus(FocusState.Programmatic); name.SelectAll(); card.StartBringIntoView(); };
        return card;
    }

    static Button Tool(string glyph, string tip, bool enabled, Action act)
    {
        var b = new Button { Width = 32, Height = 32, Padding = new Thickness(0), IsEnabled = enabled, Content = new FontIcon { Glyph = glyph, FontSize = 14 } };
        ToolTipService.SetToolTip(b, tip);
        AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => act();
        return b;
    }

    void Move(int from, int to)
    {
        var g = _live.ClearGroups[from];
        void Put(int at) { if (_live.ClearGroups.IndexOf(g) is >= 0 and var now) _live.ClearGroups.Move(now, Trash.At(at, _live.ClearGroups.Count - 1)); }
        _live.EditClearGroups($"Move {g.Name}", () => Put(to), () => Put(from));
    }

    Flyout GlyphPicker(ClearGroup g, FontIcon shown)
    {
        var flyout = new Flyout();
        var grid = new FlowPanel { Spacing = 4, Width = 4 * 36 + 3 * 4 };
        foreach (var (glyph, title) in ClearGroups.Icons)
        {
            var b = new Button { Width = 36, Height = 36, Padding = new Thickness(0), Content = new FontIcon { Glyph = glyph, FontSize = 16 } };
            AutomationProperties.SetName(b, title);
            ToolTipService.SetToolTip(b, title);
            b.Click += (_, _) => { var was = g.Glyph; Own($"Icon of {g.Name}", () => g.Glyph = glyph, () => g.Glyph = was); shown.Glyph = glyph; flyout.Hide(); };
            grid.Children.Add(b);
        }
        flyout.Content = grid;
        return flyout;
    }
}
