using System.Collections.ObjectModel;
using System.Collections.Specialized;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The show controls' macro panel: the macros of one collection, or all of them, as cards or as rows with their steps.
/// Running, stopping and undoing go through the engine. Name, color, icon, collections and "run when the show opens"
/// change in place; steps, triggers and variables open Settings › Macros.
/// </summary>
public sealed partial class MacrosPanel : UserControl
{
    const string AllMacros = "All macros";

    public LiveState Live => LiveState.Current;

    /// <summary>The macros of the chosen collection, in the engine's order.</summary>
    public ObservableCollection<Macro> Shown { get; } = [];

    Macro? _menuMacro;
    FrameworkElement? _menuTarget;
    Macro? _draft;
    bool _created, _syncingCollections;
    readonly CueSelection _sel;
    readonly List<Macro> _watched = [];

    public MacrosPanel()
    {
        InitializeComponent();
        Ui.WhenWide(this, 520, wide =>
        {
            Beside.Width = new(wide ? 1 : 0, GridUnitType.Star);
            Grid.SetRow(FilterBox, wide ? 0 : 1);
            Grid.SetColumn(FilterBox, wide ? 1 : 0);
            FilterBox.Margin = wide ? new(0, 8, 12, 4) : new(12, 4, 12, 4);
        });
        _sel = new CueSelection(MacroList);
        // Set here, not by x:Bind, because the view switch detaches and reattaches the items.
        MacroList.ItemsSource = Shown;
        Loaded += (_, _) =>
        {
            Live.Macros.CollectionChanged += OnMacrosChanged;
            Live.MacroCollections.CollectionChanged += OnCollectionsChanged;
            FillCollections();
            Watch();
            Rebuild();
        };
        Unloaded += (_, _) =>
        {
            Live.Macros.CollectionChanged -= OnMacrosChanged;
            Live.MacroCollections.CollectionChanged -= OnCollectionsChanged;
            Unwatch();
        };
    }

    // ---- Collections and the shown list ----
    string? Collection => CollectionBox.SelectedItem is string s && s != AllMacros ? s : null;

    void FillCollections()
    {
        var keep = CollectionBox.SelectedItem as string ?? AllMacros;
        _syncingCollections = true;
        CollectionBox.ItemsSource = new List<string> { AllMacros }.Concat(Live.MacroCollections).ToList();
        CollectionBox.SelectedItem = Live.MacroCollections.Contains(keep) ? keep : AllMacros;
        _syncingCollections = false;
    }

    void OnCollectionsChanged(object? sender, NotifyCollectionChangedEventArgs e) { FillCollections(); Rebuild(); }

    void OnCollectionPicked(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncingCollections) Rebuild();
    }

    void OnMacrosChanged(object? sender, NotifyCollectionChangedEventArgs e) { Watch(); Rebuild(); }

    /// <summary>A macro joining or leaving a collection changes what shows, so the panel watches each macro's collections.</summary>
    void Watch()
    {
        Unwatch();
        foreach (var m in Live.Macros) { m.Collections.CollectionChanged += OnMemberChanged; _watched.Add(m); }
    }

    void Unwatch()
    {
        foreach (var m in _watched) m.Collections.CollectionChanged -= OnMemberChanged;
        _watched.Clear();
    }

    void OnMemberChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    /// <summary>Ensures: Shown holds, in engine order, every macro in the chosen collection, or every macro, that has the typed words.</summary>
    void Rebuild()
    {
        var c = Collection;
        var typed = FilterBox.Text.Trim();
        var want = MacroCommands.Matching(c, typed);
        if (!want.SequenceEqual(Shown))
        {
            Shown.Clear();
            foreach (var m in want) Shown.Add(m);
        }
        EmptyText.Text = typed.Length > 0 ? "No macro has these words" : c is null ? "No macros yet" : "No macros in this collection";
        EmptyText.Visibility = Shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnFilterChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Rebuild();

    // ---- Run ----
    void OnMacroInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not Macro m) return;
        if (CueSelection.CtrlDown()) _sel.Toggle(m); else if (!Ui.IsTwice(m)) Live.RunMacro(m, "Run by hand");
    }

    /// <summary>The newest history entry for a whole run of this macro. The engine names those entries "Macro {name}".</summary>
    HistoryEntry? LastRun(Macro m)
    {
        var head = "Macro " + m.Name;
        return Live.History.FirstOrDefault(h => h.IsMacro && (h.Summary == head || h.Summary.StartsWith(head + " ", StringComparison.Ordinal)));
    }

    // ---- Context menu ----
    void OnMenuOpening(object? sender, object e)
    {
        var menu = (MenuFlyout)sender!;
        _menuTarget = menu.Target as FrameworkElement;
        _menuMacro = _menuTarget is { Tag: Macro m } ? m : null; // ItemContainer has no DataContext.
        bool has = _menuMacro is not null;
        MenuStop.IsEnabled = _menuMacro?.IsRunning == true;
        MenuUndo.IsEnabled = _menuMacro is { } macro && LastRun(macro) is not null;
        MenuRun.IsEnabled = MenuEdit.IsEnabled = MenuLook.IsEnabled = MenuCollections.IsEnabled = MenuShowOpens.IsEnabled = MenuDuplicate.IsEnabled = MenuDelete.IsEnabled = has;
        MenuShowOpens.IsChecked = _menuMacro?.RunsWhenShowOpens == true;
        FillCollectionMenu();
        UndoMenu.Fill(menu, MacroCommands.Scope);
    }

    /// <summary>One check item per collection, as ProPresenter's Add To and Move To, then a new collection that the macro joins.</summary>
    void FillCollectionMenu()
    {
        MenuCollections.Items.Clear();
        if (_menuMacro is not { } m) return;
        foreach (var c in Live.MacroCollections)
        {
            var item = new ToggleMenuFlyoutItem { Text = c, IsChecked = m.Collections.Contains(c) };
            item.Click += (_, _) => MacroCommands.SetMember(m, c, item.IsChecked);
            MenuCollections.Items.Add(item);
        }
        if (MenuCollections.Items.Count > 0) MenuCollections.Items.Add(new MenuFlyoutSeparator());
        var add = new MenuFlyoutItem { Text = "New collection", Icon = new FontIcon { Glyph = "" } };
        add.Click += (_, _) => AskCollection(m);
        MenuCollections.Items.Add(add);
    }

    void OnMenuRun(object sender, RoutedEventArgs e) { if (_menuMacro is { } m) Live.RunMacro(m, "Run by hand"); }

    void OnMenuStop(object sender, RoutedEventArgs e) { if (_menuMacro is { } m) Live.StopMacro(m); }

    void OnStopAll(object sender, RoutedEventArgs e) => Live.StopMacros();

    void OnMenuUndo(object sender, RoutedEventArgs e)
    {
        if (_menuMacro is { } m && LastRun(m) is { } entry) Live.UndoMacro(entry);
    }

    void OnMenuEdit(object sender, RoutedEventArgs e) { if (_menuMacro is { } m) OpenEditor(m); }

    void OnMenuLook(object sender, RoutedEventArgs e)
    {
        if (_menuMacro is not { } m) return;
        LookSetup.Edit(m);
        LookFlyout.ShowAt(_menuTarget ?? MacroList);
        DispatcherQueue.Post(LookSetup.FocusName);
    }

    void OnLookClosed(object? sender, object e) => LookSetup.Edit(new Macro()); // Let go of the macro, so later typing cannot rename it.

    void OnLookEditSteps(object sender, RoutedEventArgs e)
    {
        var m = LookSetup.Macro;
        LookFlyout.Hide();
        if (m is not null && Live.Macros.Contains(m)) OpenEditor(m);
    }

    void OnMenuShowOpens(object sender, RoutedEventArgs e)
    {
        if (_menuMacro is { } m) m.RunsWhenShowOpens = MenuShowOpens.IsChecked;
    }

    void OnMenuDuplicate(object sender, RoutedEventArgs e) { if (_menuMacro is { } m) MacroCommands.Duplicate(m); }

    /// <summary>Deletes, and asks first only when a slide or another macro uses it; "Undo delete" in this menu, or Ctrl+Z, brings the macro back.</summary>
    void OnMenuDelete(object sender, RoutedEventArgs e) { if (_menuMacro is { } m) Ask.Delete(Ask.CardOf(MacroList, m), m, () => MacroCommands.Delete(m)); }

    static void OpenEditor(Macro m)
    {
        Pages.MacrosSettingsPage.PendingMacro = m;
        MainWindow.Current?.OpenSettings(typeof(Pages.MacrosSettingsPage));
    }

    // ---- View ----
    void OnViewChanged(object? sender, EventArgs e)
    {
        if (MacroList is null) return;
        bool list = MacroViewMode.SelectedIndex == 1;
        // ItemsView keeps realized items when only the template changes, so one item kept the old look. Detaching the
        // items first makes every item build again with the new template.
        MacroList.ItemsSource = null;
        MacroList.Layout = list
            ? new UniformGridLayout { MinItemWidth = 270, MinColumnSpacing = 8, MinRowSpacing = 2, ItemsStretch = UniformGridLayoutItemsStretch.Fill }
            : new UniformGridLayout { MinItemWidth = 84, MinColumnSpacing = 8, MinRowSpacing = 8, ItemsStretch = UniformGridLayoutItemsStretch.Fill };
        MacroList.ItemTemplate = (DataTemplate)Resources[list ? "MacroRowTemplate" : "MacroCardTemplate"];
        MacroList.ItemsSource = Shown;
    }

    // ---- New macro ----
    void OnNewMacro(SplitButton sender, SplitButtonClickEventArgs args) => StartNewMacro();

    void OnNewMacroItem(object sender, RoutedEventArgs e) => StartNewMacro();

    /// <summary>
    /// Opens the new macro flyout on a draft. Ensures: the draft joins the macro list only on Create or Add steps; a
    /// dismissed flyout leaves no empty macro behind. The draft is in the shown collection, so it appears where the operator looks.
    /// </summary>
    void StartNewMacro()
    {
        _created = false;
        _draft = new Macro
        {
            Name = MacroCommands.UniqueMacroName("New macro"),
            Glyph = GlyphOption.All[0].Glyph,
            Color = MacroSwatch.All[Live.Macros.Count % MacroSwatch.All.Count].Color,
        };
        if (Collection is { } c) _draft.Collections.Add(c);
        NewSetup.Edit(_draft);
        NewFlyout.ShowAt(NewMacroButton);
        DispatcherQueue.Post(NewSetup.FocusName);
    }

    Macro? Create()
    {
        if (_draft is not { } m) return null;
        MacroCommands.Add(m);
        _created = true;
        NewFlyout.Hide();
        return m;
    }

    void OnCreate(object sender, RoutedEventArgs e) => Create();

    void OnCreateAndEdit(object sender, RoutedEventArgs e) { if (Create() is { } m) OpenEditor(m); }

    void OnNewSetupKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        Create();
    }

    void OnNewClosed(object? sender, object e)
    {
        if (!_created) _draft = null;
        NewSetup.Edit(new Macro());
    }

    // ---- New collection ----
    Macro? _joining;

    void OnNewCollectionItem(object sender, RoutedEventArgs e) => AskCollection(null);

    /// <summary>Asks for a name; the new collection shows at once, and a macro from the menu joins it.</summary>
    void AskCollection(Macro? join)
    {
        _joining = join;
        CollectionName.Text = MacroCommands.UniqueName("New collection", n => Live.MacroCollections.Contains(n));
        CollectionFlyout.ShowAt(join is not null && _menuTarget is not null ? _menuTarget : CollectionBox);
        DispatcherQueue.Post(() => { CollectionName.Focus(FocusState.Programmatic); CollectionName.SelectAll(); });
    }

    void AddCollection()
    {
        var name = MacroCommands.AddCollection(CollectionName.Text);
        if (_joining is { } m) MacroCommands.SetMember(m, name, true);
        _joining = null;
        CollectionFlyout.Hide();
        CollectionBox.SelectedItem = name;
    }

    void OnAddCollection(object sender, RoutedEventArgs e) => AddCollection();

    void OnCollectionNameKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        AddCollection();
    }
}
