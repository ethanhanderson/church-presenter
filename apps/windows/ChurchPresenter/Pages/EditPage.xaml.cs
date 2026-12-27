using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Pages;

/// <summary>
/// The Edit page: a tab for each open item in <see cref="EditSession.Documents"/>, and under the tabs the editor for the
/// selected one. EditSession owns the tabs, so they survive page switches; this page mirrors them into the TabView.
/// </summary>
public sealed partial class EditPage : Page
{
    readonly Dictionary<Type, UserControl> _editors = [];
    bool _syncing;

    /// <summary>Opens the Edit page with a target in a tab: a ServiceItem, Theme, PropItem, StageLayout, Shader or Mask.</summary>
    public static void Open(object target, PresentationView? view = null, StartArrangement start = StartArrangement.Playing)
    {
        EditSession.Open(target, view, start);
        Navigate();
    }

    /// <summary>Opens a stage layout by name, for the Show page, which knows a screen's layout by name. An unknown name opens the chooser.</summary>
    public static void OpenLayout(string name)
    {
        if (StageLayout.All.FirstOrDefault(l => l.Name == name) is { } layout) EditSession.Open(layout);
        else EditSession.OpenChooser();
        Navigate();
    }

    static void Navigate()
    {
        if (App.Window?.Content is not FrameworkElement root || root.FindName("Nav") is not NavigationView nav) return;
        _opening = true;
        try { nav.SelectedItem = nav.MenuItems[1]; }
        finally { _opening = false; }
    }

    // True while Open brings the page forward for a target of its own.
    static bool _opening;

    /// <summary>
    /// Call when the user goes from the Show page to this page: the item selected in the service opens in a tab, or its open
    /// tab is selected. A media item has nothing to edit here, so the tabs stay as they were.
    /// </summary>
    public static void OpenShowSelection()
    {
        if (!_opening && LiveState.Current.SelectedItem is { Kind: not ItemKind.Media } item) EditSession.Open(item);
    }

    public EditPage()
    {
        InitializeComponent();
        Chooser.Picked += (target, view) => EditSession.Open(target, view, StartArrangement.Default);
        Tabs.TabItemsChanged += (_, _) => OnTabsReordered();
        var keys = new CommandKeys(this, () =>
        [
            KeyAction.For("TabNew", EditSession.OpenChooser),
            KeyAction.For("TabClose", () => EditSession.Close(EditSession.Selected)),
            KeyAction.For("TabNext", () => Step(1)),
            KeyAction.For("TabPrevious", () => Step(-1)),
        ]);
        Loaded += (_, _) =>
        {
            keys.Attach();
            EditSession.Documents.CollectionChanged += OnDocumentsChanged;
            EditSession.SelectedChanged += ShowSelected;
            EditorSwitch.Requested += OnViewRequested;
            UndoStack.Edit.Changed += OnEdited;
            Trash.Changed += OnDeleted;
            LiveState.Current.OutputChanged += RefreshHeaders;
            LiveState.Current.ServiceChanged += OnServiceChanged;
            // The Show page can remove items or open another service while this page is away.
            EditSession.Prune();
            RebuildTabs();
            ShowSelected();
        };
        Unloaded += (_, _) =>
        {
            keys.Detach();
            EditSession.Documents.CollectionChanged -= OnDocumentsChanged;
            EditSession.SelectedChanged -= ShowSelected;
            EditorSwitch.Requested -= OnViewRequested;
            UndoStack.Edit.Changed -= OnEdited;
            Trash.Changed -= OnDeleted;
            LiveState.Current.OutputChanged -= RefreshHeaders;
            LiveState.Current.ServiceChanged -= OnServiceChanged;
        };
    }

    // ---- Tabs ----

    void OnDocumentsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // A drag reorder moves the documents to match the TabView; rebuilding the strip inside its own event would re-enter it.
        if (!_syncing) RebuildTabs();
    }

    void OnServiceChanged() { EditSession.Prune(); RefreshHeaders(); }

    /// <summary>The library dialog over this page can delete what a tab shows. An edit there would then be lost, so the tab closes.</summary>
    void OnDeleted() => DispatcherQueue.TryEnqueue(EditSession.Prune);

    /// <summary>Makes the TabView match the open documents. Tabs are few, so the strip is rebuilt; kept tabs keep their item.</summary>
    void RebuildTabs()
    {
        _syncing = true;
        try
        {
            var byDoc = Tabs.TabItems.OfType<TabViewItem>().ToDictionary(t => (EditDocument)t.Tag);
            Tabs.TabItems.Clear();
            foreach (var d in EditSession.Documents) Tabs.TabItems.Add(byDoc.TryGetValue(d, out var t) ? t : MakeTab(d));
            Tabs.SelectedItem = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => ReferenceEquals(t.Tag, EditSession.Selected));
        }
        finally { _syncing = false; }
        RefreshHeaders();
    }

    static TabViewItem MakeTab(EditDocument d)
    {
        var title = new TextBlock { Style = (Style)Application.Current.Resources["EditorTabTitleStyle"] };
        var live = new Border
        {
            Style = (Style)Application.Current.Resources["EditorTabLiveTagStyle"],
            Child = new TextBlock { Text = "Live", Style = (Style)Application.Current.Resources["EditorTabLiveTextStyle"] },
        };
        var tab = new TabViewItem
        {
            Tag = d,
            Header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { title, live } },
            IconSource = new FontIconSource { Glyph = d.Glyph },
        };
        AutomationProperties.SetAutomationId(tab, "Tab_" + d.Kind);
        return tab;
    }

    /// <summary>Redraws tab titles and live tags; the targets have no common change event, so edits and output changes call this.</summary>
    void RefreshHeaders()
    {
        foreach (var tab in Tabs.TabItems.OfType<TabViewItem>())
        {
            var d = (EditDocument)tab.Tag;
            var panel = (StackPanel)tab.Header;
            ((TextBlock)panel.Children[0]).Text = d.Title;
            panel.Children[1].Visibility = d.IsLive ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(tab, d.IsLive ? d.Title + ", live" : d.Title);
            ToolTipService.SetToolTip(tab, d.Target is ServiceItem i && Library.IsOpened(i) ? $"{d.Title} · library only, not in this service" : d.Title);
        }
    }

    void OnTabSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || Tabs.SelectedItem is not TabViewItem { Tag: EditDocument d }) return;
        EditSession.Selected = d;
    }

    /// <summary>A drag reorders the TabView; the documents follow, so the order survives a page switch.</summary>
    void OnTabsReordered()
    {
        if (_syncing) return;
        var order = Tabs.TabItems.OfType<TabViewItem>().Select(t => (EditDocument)t.Tag).ToList();
        if (order.Count != EditSession.Documents.Count || order.SequenceEqual(EditSession.Documents)) return;
        _syncing = true;
        try
        {
            for (var i = 0; i < order.Count; i++)
            {
                var from = EditSession.Documents.IndexOf(order[i]);
                if (from != i) EditSession.Documents.Move(from, i);
            }
        }
        finally { _syncing = false; }
    }

    void OnAddTab(TabView sender, object args) => EditSession.OpenChooser();

    void OnTabClose(TabView sender, TabViewTabCloseRequestedEventArgs args) => EditSession.Close((EditDocument)args.Tab.Tag);

    void OnCloseTabKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; EditSession.Close(EditSession.Selected); }

    /// <summary>
    /// Ctrl+Z while this page shows: takes back the newest step of the editors. False when the key is not for them, because something
    /// newer that Ctrl+Z covers everywhere, such as a delete, goes first. The window calls this and not a key of the page, because
    /// after a click on the canvas the focus is outside the page.
    /// </summary>
    public bool UndoStep()
    {
        if (!KeyIsForEditor) return false;
        var steps = UndoStack.Edit;
        steps.Settle();
        if (!steps.CanUndo || LiveState.Current.UndoTime > steps.UndoTime) return false;
        steps.Undo();
        return true;
    }

    void OnRedoKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!KeyIsForEditor) return;
        args.Handled = true;
        UndoStack.Edit.Redo();
    }

    /// <summary>False in a text box, which has its own undo, and in the chooser, which edits nothing.</summary>
    bool KeyIsForEditor => EditSession.Selected.Kind != DocKind.Chooser && FocusManager.GetFocusedElement(XamlRoot) is not TextBox;

    static void Step(int by)
    {
        var docs = EditSession.Documents;
        EditSession.Selected = docs[(docs.IndexOf(EditSession.Selected) + by + docs.Count) % docs.Count];
    }

    // ---- The editor under the tabs ----

    void OnViewRequested(PresentationView view)
    {
        if (EditSession.Selected is not { Kind: DocKind.Presentation } d) return;
        d.View = view;
        ShowSelected();
    }

    void OnEdited()
    {
        EditSession.Prune();
        RefreshHeaders();
    }

    T Editor<T>() where T : UserControl, new()
    {
        if (!_editors.TryGetValue(typeof(T), out var editor))
        {
            editor = new T();
            _editors[typeof(T)] = editor;
            Host.Children.Add(editor);
        }
        return (T)editor;
    }

    void ShowSelected()
    {
        var d = EditSession.Selected;
        if (!_syncing && Tabs.SelectedItem is TabViewItem t && !ReferenceEquals(t.Tag, d))
        {
            _syncing = true;
            Tabs.SelectedItem = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(x => ReferenceEquals(x.Tag, d));
            _syncing = false;
        }
        UIElement shown = d.Target switch
        {
            ServiceItem when d.View == PresentationView.Reflow => Editor<ReflowEditor>(),
            ServiceItem => Editor<SlidesEditor>(),
            Theme theme => Editor<ThemesEditor>().Open(theme),
            PropItem prop => Editor<PropsEditor>().Open(prop),
            StageLayout layout => Editor<StageEditor>().Open(layout),
            Shader shader => Editor<ShaderEditor>().Open(shader),
            Mask mask => Editor<MaskEditor>().Open(mask),
            _ => Chooser,
        };
        foreach (UIElement child in Host.Children) child.Visibility = ReferenceEquals(child, shown) ? Visibility.Visible : Visibility.Collapsed;
        if (shown is IEditorView view) view.Activated();
        else Chooser.Activated();
    }
}
