using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using ChurchPresenter.Data;
using ChurchPresenter.Controls;
using ChurchPresenter.Pages.Macros;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.UI;

namespace ChurchPresenter.Pages;

/// <summary>
/// Settings › Macros, the macro editor: the macros on the left, the open macro's steps, triggers and dry run on the right.
/// The page edits the engine's Macro objects in place, so the Show page and the shortcuts see each change at once.
/// </summary>
public sealed partial class MacrosSettingsPage : Page, INotifyPropertyChanged
{
    /// <summary>Set before navigating here to open that macro, as the Show page's macro cards do.</summary>
    public static Macro? PendingMacro { get; set; }

    public LiveState Live { get; } = LiveState.Current;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Page-owned rows: they carry the number, the running mark and null-safe editor slots.</summary>
    public ObservableCollection<StepRow> StepRows { get; } = [];
    public ObservableCollection<TriggerRow> TriggerRows { get; } = [];
    public List<ScriptFunctionInfo> ScriptReads { get; } = ScriptFunctionInfo.Reads;
    public List<ScriptFunctionInfo> ScriptCommands { get; } = ScriptFunctionInfo.Commands;

    Macro? _current;
    public Macro? Current
    {
        get => _current;
        private set
        {
            if (_current == value) return;
            _current = value;
            Raise(nameof(Current)); Raise(nameof(MacroVisibility)); Raise(nameof(NoMacroVisibility));
            Raise(nameof(CurrentRunning)); Raise(nameof(CurrentStatus));
        }
    }

    public Visibility MacroVisibility => Current is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility NoMacroVisibility => Current is null ? Visibility.Visible : Visibility.Collapsed;
    public bool CurrentRunning => Current?.IsRunning == true;
    public string CurrentStatus => Current is null ? "" : Current.LastRun is null && !Current.IsRunning ? "Not run yet." : Current.StatusText;

    readonly DispatcherTimer _dryTimer;
    // True while the page fills controls from a macro, so their change handlers do not write back or move a shortcut.
    bool _loading;
    // True while the page itself changes StepRows, so only a drag reorder writes the order back to the macro.
    bool _syncingRows;
    readonly List<MacroStep> _watchedSteps = [];
    readonly List<MacroTrigger> _watchedTriggers = [];
    readonly List<Macro> _watchedMacros = [];

    public MacrosSettingsPage()
    {
        InitializeComponent();
        _dryTimer = Ui.Pause(250, RecomputeDryRun);
        ColorGrid.ItemsSource = MacroSwatch.All;
        GlyphGrid.ItemsSource = GlyphOption.All;
        StepRows.CollectionChanged += OnRowsChanged;
        // Set here, not by x:Bind: x:Bind starts after OnNavigatedTo, and Open needs the items to select the macro and its shortcut.
        MacroList.ItemsSource = Listed;
        MacroList.ContextFlyout = UndoMenu.Background(MacroCommands.Scope);
    }

    void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // ---- x:Bind helpers ----
    public static SolidColorBrush Brush(Color c) => new(c);
    public static Visibility Shown(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility Hidden(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
    public static string DeleteName(string name) => $"Delete variable {name}";

    // ---- Navigation ----
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Macros);
        Live.OutputChanged += OnOutputChanged;
        Live.Macros.CollectionChanged += OnMacrosChanged;
        Live.Variables.CollectionChanged += OnVariablesChanged;
        Live.MacroCollections.CollectionChanged += OnCollectionsChanged;
        OnVariablesChanged(null, null);
        WatchMacros();
        var open = PendingMacro is { } p && Live.Macros.Contains(p) ? p : Live.Macros.FirstOrDefault();
        PendingMacro = null;
        // A macro opened from the Show page shows even when the list filter would hide it.
        if (open is not null && Filter is { } f && !open.Collections.Contains(f)) _filter = null;
        FillCollections();
        RebuildList();
        MacroList.SelectedItem = open;
        if (open is not null && Current != open) Open(open);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _dryTimer.Stop();
        Live.OutputChanged -= OnOutputChanged;
        Live.Macros.CollectionChanged -= OnMacrosChanged;
        Live.Variables.CollectionChanged -= OnVariablesChanged;
        Live.MacroCollections.CollectionChanged -= OnCollectionsChanged;
        UnwatchMacros();
        Open(null);
    }

    // ---- The macro list ----
    /// <summary>The macros the list shows: those in the chosen collection, or all, in engine order.</summary>
    public ObservableCollection<Macro> Listed { get; } = [];
    const string AllMacros = "All macros";
    string? _filter;
    bool _syncingCollections;
    string? Filter => _filter is { } f && Live.MacroCollections.Contains(f) ? f : null;

    void WatchMacros()
    {
        UnwatchMacros();
        foreach (var m in Live.Macros)
        {
            m.PropertyChanged += OnAnyMacroChanged;
            m.Collections.CollectionChanged += OnMemberChanged;
            _watchedMacros.Add(m);
        }
    }

    void UnwatchMacros()
    {
        foreach (var m in _watchedMacros)
        {
            m.PropertyChanged -= OnAnyMacroChanged;
            m.Collections.CollectionChanged -= OnMemberChanged;
        }
        _watchedMacros.Clear();
    }

    void OnMacrosChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        WatchMacros();
        RebuildList();
        if (Current is not null && !Live.Macros.Contains(Current)) Open(Listed.FirstOrDefault() ?? Live.Macros.FirstOrDefault());
    }

    void OnMemberChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildList();
        ShowMembership();
    }

    void OnCollectionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        FillCollections();
        RebuildList();
        ShowMembership();
    }

    void FillCollections()
    {
        _syncingCollections = true;
        CollectionBox.ItemsSource = new List<string> { AllMacros }.Concat(Live.MacroCollections).ToList();
        CollectionBox.SelectedItem = Filter ?? AllMacros;
        _syncingCollections = false;
    }

    void OnCollectionPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingCollections) return;
        _filter = CollectionBox.SelectedItem is string s && s != AllMacros ? s : null;
        RebuildList();
        // The editor shows a macro from the list the operator chose, not one the filter now hides.
        if (Listed.Count > 0 && (Current is null || !Listed.Contains(Current))) MacroList.SelectedItem = Listed[0];
    }

    /// <summary>Ensures: Listed matches the filter, and the open macro stays selected when it is listed.</summary>
    void RebuildList()
    {
        var f = Filter;
        var want = Live.Macros.Where(m => f is null || m.Collections.Contains(f)).ToList();
        if (want.SequenceEqual(Listed)) return;
        _loading = true;
        Listed.Clear();
        foreach (var m in want) Listed.Add(m);
        MacroList.SelectedItem = Current is not null && Listed.Contains(Current) ? Current : null;
        _loading = false;
    }

    // ---- Collections ----
    // The name box serves both a new collection (null) and a rename (the old name).
    string? _renaming;
    // The macro that joins a new collection made from its Collections button.
    Macro? _joining;

    void OnCollectionMenuOpening(object? sender, object e) => RenameCollectionItem.IsEnabled = DeleteCollectionItem.IsEnabled = Filter is not null;

    void OnNewCollection(object sender, RoutedEventArgs e) => AskCollectionName(null);

    void OnRenameCollection(object sender, RoutedEventArgs e) { if (Filter is { } f) AskCollectionName(f); }

    /// <summary>Removes only the grouping; the macros stay under All macros, as in ProPresenter.</summary>
    void OnDeleteCollection(object sender, RoutedEventArgs e)
    {
        if (Filter is not { } f) return;
        _filter = null;
        MacroCommands.RemoveCollection(f);
    }

    /// <summary>
    /// Opens the name box. Ensures: nothing changes until the operator confirms, so a box that closes leaves no collection behind.
    /// </summary>
    void AskCollectionName(string? renaming, Macro? join = null)
    {
        _renaming = renaming;
        _joining = join;
        CollectionNameBox.Text = renaming ?? MacroCommands.UniqueName("New collection", n => Live.MacroCollections.Contains(n));
        CollectionNameButton.Content = renaming is null ? "Add" : "Rename";
        if (join is not null) CollectionNameFlyout.ShowAt(MemberButton);
        else FlyoutBase.ShowAttachedFlyout(CollectionBox);
        DispatcherQueue.TryEnqueue(() => { CollectionNameBox.Focus(FocusState.Programmatic); CollectionNameBox.SelectAll(); });
    }

    void ConfirmCollectionName()
    {
        var name = CollectionNameBox.Text.Trim();
        if (_renaming is { } old)
        {
            if (!MacroCommands.RenameCollection(old, name)) return; // An empty or taken name keeps the box open.
            _filter = name; // Only the filtered collection can be renamed, so the filter follows the new name.
        }
        else if (_joining is { } m)
        {
            // The list keeps its filter, so the macro the operator is editing stays in view.
            MacroCommands.SetMember(m, MacroCommands.AddCollection(name), true);
        }
        else _filter = MacroCommands.AddCollection(name);
        _joining = null;
        CollectionNameFlyout.Hide();
        FillCollections();
        RebuildList();
    }

    void OnCollectionNameConfirm(object sender, RoutedEventArgs e) => ConfirmCollectionName();

    void OnCollectionNameKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        ConfirmCollectionName();
    }

    /// <summary>The header button names the open macro's collections; its menu checks them on and off.</summary>
    void ShowMembership()
    {
        if (Current is not { } m) return;
        MemberText.Text = m.Collections.Count switch { 0 => "None", 1 => m.Collections[0], var n => $"{n} collections" };
    }

    void OnMemberMenuOpening(object? sender, object e)
    {
        MemberMenu.Items.Clear();
        if (Current is not { } m) return;
        foreach (var c in Live.MacroCollections)
        {
            var item = new ToggleMenuFlyoutItem { Text = c, IsChecked = m.Collections.Contains(c) };
            item.Click += (_, _) => MacroCommands.SetMember(m, c, item.IsChecked);
            MemberMenu.Items.Add(item);
        }
        if (MemberMenu.Items.Count > 0) MemberMenu.Items.Add(new MenuFlyoutSeparator());
        var add = new MenuFlyoutItem { Text = "New collection", Icon = new FontIcon { Glyph = "" } };
        add.Click += (_, _) => AskCollectionName(null, m);
        MemberMenu.Items.Add(add);
    }

    /// <summary>A list item reads its macro's name and run state to screen readers, so it follows StateName.</summary>
    void OnAnyMacroChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Macro.StateName) || sender is not Macro m) return;
        if (MacroList.ContainerFromItem(m) is ListViewItem item) AutomationProperties.SetName(item, m.StateName);
    }

    void OnMacroContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is Macro m) AutomationProperties.SetName(args.ItemContainer, m.StateName);
    }

    void OnMacroSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (MacroList.SelectedItem is Macro m) Open(m);
    }

    void OnAddMacro(object sender, RoutedEventArgs e)
    {
        var m = new Macro { Name = MacroCommands.UniqueMacroName("New macro"), Glyph = GlyphOption.All[0].Glyph, Color = MacroSwatch.All[Live.Macros.Count % MacroSwatch.All.Count].Color };
        // A new macro joins the collection the list shows, so it appears where the operator is looking.
        if (Filter is { } f) m.Collections.Add(f);
        Live.Macros.Add(m);
        MacroList.SelectedItem = m;
        MacroList.ScrollIntoView(m);
        // The name is the first thing to change on a new macro, so put the caret there with the text selected.
        DispatcherQueue.TryEnqueue(() => { MacroName.Focus(FocusState.Programmatic); MacroName.SelectAll(); });
    }

    void OnRunFromMenu(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Macro m) Live.RunMacro(m, "Run from the macro editor");
    }

    void OnDeleteMacroFromMenu(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Macro m) Delete(m);
    }

    void OnMacroMenuOpening(object? sender, object e) { if (sender is MenuFlyout menu) UndoMenu.Fill(menu, MacroScope); }

    /// <summary>The context menu needs a mouse, so the Delete key on the list does the same.</summary>
    void OnMacroListKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Delete || MacroList.SelectedItem is not Macro m) return;
        e.Handled = true;
        Delete(m);
    }

    const string MacroScope = MacroCommands.Scope;

    void OnDuplicateFromMenu(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Macro m) MacroList.SelectedItem = MacroCommands.Duplicate(m);
    }

    /// <summary>
    /// Deletes, and asks first only when a slide or another macro uses it: Ctrl+Z or "Undo delete" in the list's menu puts the macro back with its steps,
    /// triggers and look. A restored macro gives up a name or shortcut that another macro took meanwhile.
    /// </summary>
    void Delete(Macro m) => Ask.Delete((FrameworkElement?)MacroList.ContainerFromItem(m) ?? MacroList, m, () => Remove(m));

    void Remove(Macro m)
    {
        int at = Listed.IndexOf(m);
        if (Current == m) Open(null);
        MacroCommands.Delete(m, restored => { if (IsLoaded && Listed.Contains(restored)) MacroList.SelectedItem = restored; });
        // Only the open macro's delete moves the selection; deleting another macro keeps the open one.
        if (Current is null && Listed.Count > 0) MacroList.SelectedItem = Listed[Math.Clamp(at, 0, Listed.Count - 1)];
    }

    /// <summary>Puts a step or trigger back into its macro; the open macro redraws its rows.</summary>
    void AfterPartRestore(Macro m)
    {
        m.Touch();
        if (IsLoaded && Current == m) Open(m);
    }

    // ---- Open one macro ----
    void OnNameEntered(object sender, RoutedEventArgs e) { if (Current is { } m) MacroCommands.BeginName(m); }
    void OnNameLeft(object sender, RoutedEventArgs e) => MacroCommands.EndName();

    void Open(Macro? m)
    {
        if (m != Current) MacroCommands.EndName();
        if (Current is { } old) old.PropertyChanged -= OnCurrentChanged;
        UnwatchSteps();
        UnwatchTriggers();
        _dryTimer.Stop();
        Current = m;

        // Choice lists are read again here, because the bins, timers and items can change while the page is away.
        _syncingRows = true;
        StepRows.Clear();
        TriggerRows.Clear();
        _syncingRows = false;
        StructureInfo.IsOpen = false;
        if (m is null) return;

        m.PropertyChanged += OnCurrentChanged;
        _syncingRows = true;
        foreach (var s in m.Steps) StepRows.Add(MakeRow(s));
        _syncingRows = false;
        foreach (var t in m.Triggers) TriggerRows.Add(new TriggerRow(t, OnTriggerKindChanged));
        foreach (var s in m.Steps) Watch(s);
        foreach (var t in m.Triggers) Watch(t);
        Renumber();

        _loading = true;
        if (MacroList.SelectedItem != m) MacroList.SelectedItem = m;
        _loading = false;
        ShowShortcut();
        PaintTile();
        ShowMembership();
        UpdateTriggerCount();
        ShowStructure(m.Reindent());
        RecomputeDryRun();
    }

    void OnCurrentChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Macro.CurrentStep) or nameof(Macro.IsRunning):
                Renumber();
                Raise(nameof(CurrentRunning)); Raise(nameof(CurrentStatus));
                // When a run ends, the dry run starts from the new output.
                if (Current is { IsRunning: false }) ScheduleDryRun();
                break;
            case nameof(Macro.StatusText):
                Raise(nameof(CurrentStatus));
                break;
            case nameof(Macro.Name):
                Current?.Touch();
                break;
            case nameof(Macro.Shortcut):
                ShowShortcut();
                break;
        }
    }

    // ---- Header: tile, shortcut, run ----
    void PaintTile()
    {
        if (Current is not { } m) return;
        HeaderTile.Background = new SolidColorBrush(m.Color);
        HeaderGlyph.Glyph = m.Glyph;
    }

    void OnColorPicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not MacroSwatch s || Current is not { } m) return;
        m.Color = s.Color;
        AfterTileChange(m);
    }

    void OnGlyphPicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not GlyphOption g || Current is not { } m) return;
        m.Glyph = g.Glyph;
        AfterTileChange(m);
    }

    /// <summary>
    /// Macro.Color and Macro.Glyph raise no change, so the list tile cannot follow them by binding.
    /// Replacing the item with itself makes every list of macros draw it again, the Show page cards included.
    /// </summary>
    void AfterTileChange(Macro m)
    {
        PaintTile();
        ShowMembership();
        int at = Live.Macros.IndexOf(m);
        if (at < 0) return;
        _loading = true;
        Live.Macros[at] = m;
        MacroList.SelectedItem = m;
        _loading = false;
        m.Touch();
    }

    void ShowShortcut()
    {
        var key = Current?.Shortcut is { Length: > 0 } k ? k : "None";
        ShortcutButton.Content = key;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ShortcutButton, $"Keyboard shortcut, {key}");
    }

    async void OnShortcut(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m) return;
        await Controls.KeyDialog.ShowAsync(XamlRoot, m);
        ShortcutButton.Focus(FocusState.Programmatic);
    }

    void OnRun(object sender, RoutedEventArgs e)
    {
        if (Current is { } m) Live.RunMacro(m, "Run from the macro editor");
    }

    void OnStop(object sender, RoutedEventArgs e)
    {
        if (Current is { } m) Live.StopMacro(m);
    }

    // ---- Steps ----
    void Watch(MacroStep s) { s.PropertyChanged += OnStepEdited; _watchedSteps.Add(s); }

    void UnwatchSteps()
    {
        foreach (var s in _watchedSteps) s.PropertyChanged -= OnStepEdited;
        _watchedSteps.Clear();
    }

    void OnStepEdited(object? sender, PropertyChangedEventArgs e)
    {
        // Each field edit also raises Summary; react once per edit. Touch sets Depth and the rows set Error,
        // so those changes come from an edit already handled; reacting again would start the edit loop again.
        if (e.PropertyName is nameof(MacroStep.Summary) or nameof(MacroStep.Depth) or nameof(MacroStep.Indent) or nameof(MacroStep.Error)) return;
        Edited();
    }

    void Edited()
    {
        if (Current is not { } m) return;
        m.Touch();
        ShowStructure(m.Reindent());
        ScheduleDryRun();
    }

    /// <summary>An If or Repeat without its End runs to the last step, so the page says so before the operator runs it.</summary>
    void ShowStructure(string? problem)
    {
        StructureInfo.Message = problem ?? "";
        StructureInfo.IsOpen = problem is not null;
    }

    /// <summary>Every row comes from here, so each row knows its macro and can ask to be built again.</summary>
    StepRow MakeRow(MacroStep s) => StepRow.For(s, Current, OnRowStale);

    /// <summary>
    /// A row whose editors no longer fit its step is replaced. The replace waits for the ComboBox
    /// to finish its own selection change, because removing a control inside its handler can fail.
    /// </summary>
    void OnRowStale(StepRow row) => DispatcherQueue.TryEnqueue(() =>
    {
        int at = StepRows.IndexOf(row);
        if (at < 0) return;
        _syncingRows = true;
        StepRows[at] = MakeRow(row.Step);
        _syncingRows = false;
        Renumber();
    });

    void OnAddStep(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m || (sender as FrameworkElement)?.Tag is not string kind) return;
        var step = NewStep(kind);
        var row = AddStepRow(m, step);
        // An If or Repeat without an End is not valid, so the block comes complete and the operator adds steps inside it.
        if (step is IfStep or RepeatStep) AddStepRow(m, new EndStep());
        Renumber();
        StepList.ScrollIntoView(row);
        Edited();
    }

    StepRow AddStepRow(Macro m, MacroStep step)
    {
        m.Steps.Add(step);
        Watch(step);
        var row = MakeRow(step);
        _syncingRows = true;
        StepRows.Add(row);
        _syncingRows = false;
        return row;
    }

    /// <summary>A custom layer is the usual target, because only custom layers take content; a built-in layer gets an opacity change.</summary>
    LayerStep NewLayerStep()
    {
        var layer = Live.Layers.FirstOrDefault(l => l.IsCustom && l.IsVisual) ?? Live.Layers.FirstOrDefault(l => l.IsVisual);
        return new LayerStep
        {
            Layer = layer?.Name ?? "",
            Content = MacroChoices.DefaultContent(layer),
            SetOpacity = layer is { IsCustom: false },
            Opacity = 100,
            Fade = layer is { IsCustom: false } ? 1 : 0,
        };
    }

    /// <summary>A new step starts complete where it can, so it does something useful in the dry run at once.</summary>
    MacroStep NewStep(string kind) => kind switch
    {
        "cue" => new CueStep { Source = SourceCatalog.All.FirstOrDefault(s => !s.Missing)?.Name ?? "" },
        "clear" => new ClearStep { Layers = ["slide"] },
        "cleargroup" => new ClearGroupStep { Group = Live.ClearGroups.FirstOrDefault()?.Name ?? "" },
        "input" => new AudioInputStep { Input = AudioInputs.All.FirstOrDefault()?.Name ?? "" },
        "capture" => new CaptureStep { Capture = Captures.All.FirstOrDefault()?.Name ?? "" },
        "prop" => new PropStep { Prop = PropCatalog.All.FirstOrDefault()?.Name ?? "", Mode = PropMode.Show },
        "message" => new MessageStep { Message = Live.Messages.FirstOrDefault()?.Name ?? "" },
        "stage" => new StageMessageStep(),
        "wholelook" => new LookStep { Look = LookPresets.All[0].Name },
        "look" => new LookStep { Screen = Live.Screens.FirstOrDefault(s => s.Group == ScreenGroup.Audience)?.Key ?? "", Look = LookCatalog.All[0].Name },
        "output" => new OutputStep { Group = ScreenGroup.Audience, On = true },
        "lock" => new LockStep { Layer = "media", Lock = true },
        "timer" => new TimerStep { Timer = Live.Timers.FirstOrDefault()?.Name ?? "", Op = TimerOp.Restart },
        "goto" => new GoToStep { Item = Live.Items.FirstOrDefault()?.Title ?? "" },
        "wait" => new WaitStep { Seconds = 2 },
        "layer" => NewLayerStep(),
        "if" => new IfStep(),
        "else" => new ElseStep(),
        "end" => new EndStep(),
        "repeat" => new RepeatStep(),
        "setvar" => new SetVariableStep(),
        "script" => new ScriptStep(),
        "runmacro" => new RunMacroStep { Macro = Live.Macros.FirstOrDefault(x => x != Current)?.Name ?? "" },
        _ => new WaitMediaStep { Layer = "media" },
    };

    /// <summary>One tick for each day. No tick and all ticks are the same: every day.</summary>
    void OnDaysOpening(object? sender, object e)
    {
        if (sender is not MenuFlyout { Target: DropDownButton { DataContext: TriggerRow row } } menu) return;
        menu.Items.Clear();
        var trigger = row.Trigger;
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var item = new ToggleMenuFlyoutItem { Text = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(day), IsChecked = trigger.Days.Contains(day) };
            item.Click += (_, _) =>
            {
                var days = trigger.Days.Where(d => d != day).Concat(item.IsChecked ? new[] { day } : []).Order().ToArray();
                trigger.Days = days.Length == 7 ? [] : days;
            };
            menu.Items.Add(item);
        }
    }

    void OnDeleteStep(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m || (sender as FrameworkElement)?.Tag is not StepRow row) return;
        row.Step.PropertyChanged -= OnStepEdited;
        _watchedSteps.Remove(row.Step);
        int at = m.Steps.IndexOf(row.Step);
        m.Steps.Remove(row.Step);
        _syncingRows = true;
        StepRows.Remove(row);
        _syncingRows = false;
        Renumber();
        Edited();
        var step = row.Step;
        Trash.Push("steps", $"step “{step.Summary}”", () =>
        {
            if (m.Steps.Contains(step)) return;
            m.Steps.Insert(Trash.At(at, m.Steps.Count), step);
            AfterPartRestore(m);
        });
    }

    /// <summary>
    /// A drag reorder removes the row and adds it again. On the add, the page copies the new order to the macro,
    /// because the engine runs Macro.Steps, not the rows.
    /// </summary>
    void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_syncingRows || e.Action != NotifyCollectionChangedAction.Add || Current is not { } m) return;
        for (int i = 0; i < StepRows.Count && i < m.Steps.Count; i++)
        {
            var want = StepRows[i].Step;
            int from = m.Steps.IndexOf(want);
            if (from >= 0 && from != i) m.Steps.Move(from, i);
        }
        Renumber();
        Edited();
    }

    void Renumber()
    {
        var m = Current;
        for (int i = 0; i < StepRows.Count; i++)
        {
            StepRows[i].Number = i + 1;
            StepRows[i].IsCurrent = m is { IsRunning: true } && m.CurrentStep == i;
        }
        NoSteps.Visibility = StepRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- Triggers ----
    void Watch(MacroTrigger t) { t.PropertyChanged += OnTriggerEdited; _watchedTriggers.Add(t); }

    void UnwatchTriggers()
    {
        foreach (var t in _watchedTriggers) t.PropertyChanged -= OnTriggerEdited;
        _watchedTriggers.Clear();
    }

    void OnTriggerEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MacroTrigger.Summary)) return;
        UpdateTriggerCount();
        Edited();
    }

    /// <summary>
    /// The value editor depends on the kind, so a kind change replaces the row. The replace waits for the ComboBox
    /// to finish its own selection change, because removing a control inside its handler can fail.
    /// </summary>
    void OnTriggerKindChanged(TriggerRow row) => DispatcherQueue.TryEnqueue(() =>
    {
        int at = TriggerRows.IndexOf(row);
        if (at >= 0) TriggerRows[at] = new TriggerRow(row.Trigger, OnTriggerKindChanged);
    });

    void OnAddTrigger(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m) return;
        var t = new MacroTrigger { Kind = TriggerKind.ClockTime, Value = MacroChoices.DefaultValue(TriggerKind.ClockTime) };
        m.Triggers.Add(t);
        Watch(t);
        TriggerRows.Add(new TriggerRow(t, OnTriggerKindChanged));
        TriggerExpander.IsExpanded = true;
        UpdateTriggerCount();
        m.Touch();
    }

    void OnRemoveTrigger(object sender, RoutedEventArgs e)
    {
        if (Current is not { } m || (sender as FrameworkElement)?.Tag is not TriggerRow row) return;
        row.Trigger.PropertyChanged -= OnTriggerEdited;
        _watchedTriggers.Remove(row.Trigger);
        int at = m.Triggers.IndexOf(row.Trigger);
        m.Triggers.Remove(row.Trigger);
        TriggerRows.Remove(row);
        UpdateTriggerCount();
        m.Touch();
        var trigger = row.Trigger;
        Trash.Push("triggers", $"trigger “{trigger.Summary}”", () =>
        {
            if (m.Triggers.Contains(trigger)) return;
            m.Triggers.Insert(Trash.At(at, m.Triggers.Count), trigger);
            AfterPartRestore(m);
        });
    }

    void UpdateTriggerCount()
    {
        var m = Current;
        int on = m?.Triggers.Count(t => t.IsEnabled) ?? 0, all = m?.Triggers.Count ?? 0;
        TriggerCount.Text = all == 0 ? "Only by hand" : on == all ? $"{all} on" : $"{on} of {all} on";
    }

    void OnScriptHelp(object sender, RoutedEventArgs e) => ScriptHelpTip.IsOpen = !ScriptHelpTip.IsOpen;

    // ---- Variables ----

    /// <summary>
    /// The dry run rebuilds the variable list after each pass, so this handler only updates the empty text.
    /// It must not start a dry run, or each dry run would start the next.
    /// </summary>
    void OnVariablesChanged(object? sender, NotifyCollectionChangedEventArgs? e) =>
        NoVariables.Visibility = Live.Variables.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The dry run replaces the variable objects, so the delete finds the variable by name, not by reference.</summary>
    void OnDeleteVariable(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not MacroVariable v) return;
        if (Live.Variables.FirstOrDefault(x => string.Equals(x.Name, v.Name, StringComparison.OrdinalIgnoreCase)) is not { } now) return;
        int at = Live.Variables.IndexOf(now);
        Live.Variables.Remove(now);
        ScheduleDryRun();
        Trash.Push("variables", $"variable {now.Name}", () =>
        {
            if (Live.Variables.Any(x => string.Equals(x.Name, now.Name, StringComparison.OrdinalIgnoreCase))) return;
            Live.Variables.Insert(Trash.At(at, Live.Variables.Count), now);
            if (IsLoaded) ScheduleDryRun();
        });
    }

    void OnVariableTextChanged(object sender, TextChangedEventArgs e) => CheckNewVariable();

    /// <summary>A name the script cannot read would make a variable no step can use, so the Add button waits for a valid name.</summary>
    void CheckNewVariable()
    {
        var name = NewVariableName.Text.Trim();
        bool valid = StepChecks.IsVariableName(name);
        AddVariableConfirm.IsEnabled = valid;
        NewVariableError.Visibility = name.Length > 0 && !valid ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnAddVariableOpening(object? sender, object e)
    {
        NewVariableName.Text = "";
        NewVariableValue.Text = "";
        CheckNewVariable();
    }

    void OnAddVariableConfirm(object sender, RoutedEventArgs e) => AddVariable();

    void OnVariableValueKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        AddVariable();
    }

    /// <summary>A number is stored as a number, so a step can count with it; other text stays text. The parse is invariant, as in Script.</summary>
    void AddVariable()
    {
        var name = NewVariableName.Text.Trim();
        if (!StepChecks.IsVariableName(name)) return;
        var text = NewVariableValue.Text.Trim();
        object value = double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : text;
        Live.SetVariable(name, value);
        AddVariableFlyout.Hide();
        ScheduleDryRun();
    }

    // ---- Dry run ----
    void OnOutputChanged()
    {
        // OutputChanged can fire inside a macro step, so only restart the timer here; the dry run waits for the tick.
        if (Current is { IsRunning: false }) ScheduleDryRun();
    }

    void ScheduleDryRun()
    {
        _dryTimer.Stop();
        _dryTimer.Start();
    }

    void RecomputeDryRun()
    {
        if (Current is not { } m) return;
        var (after, changes, notes) = Live.DryRun(m);

        var screen = Live.PreviewScreen;
        DryRunPreview.Screen = screen;
        DryRunPreview.Snapshot = after;
        DryCaption.Text = $"Dry run on {screen?.Name}. Nothing goes live until you run it.";

        DryChanges.ItemsSource = changes;
        NoChanges.Visibility = changes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DryNotes.ItemsSource = notes;
        NotesHeader.Visibility = notes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        var skipped = notes.Where(IsSkip).ToList();
        SkipInfo.Message = string.Join("\n", skipped);
        SkipInfo.IsOpen = skipped.Count > 0;
    }

    /// <summary>The engine marks each note that means a step will not do its work; a user's log() text never counts.</summary>
    bool IsSkip(string note) => Live.DrySkips.Contains(note);
}
