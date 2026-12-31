using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace ChurchPresenter.Controls.Editor;

/// <summary>A row of the object list. It does not change; the list makes other rows.</summary>
/// <param name="Depth">In how many groups the object is.</param>
/// <param name="HasTree">Some row is a group, so the others leave room for its arrow.</param>
/// <param name="Comes">The clicks that the object comes with, as "1" or "2–4"; empty when it has no build.</param>
/// <param name="Goes">The clicks that it leaves with.</param>
public sealed partial record ObjectRow(CanvasObject Object, int Depth, bool HasTree, bool IsOpen, string Comes = "", string Goes = "")
{
    /// <summary>The numbers of its builds, as they are in the list of the builds.</summary>
    public string Builds => string.Join(", ", new[] { Comes, Goes }.Where(s => s.Length > 0));
    public string BuildsTip
    {
        get
        {
            static string Say(string does, string clicks) => clicks.Length == 0 ? "" : clicks == "0" ? $"{does} by itself" : clicks.Contains('–') ? $"{does} on clicks {clicks}" : $"{does} on click {clicks}";
            return string.Join(". ", new[] { Say("Comes in", Comes), Say("Goes out", Goes) }.Where(s => s.Length > 0));
        }
    }
    public bool IsGroup => Object.Kind == CanvasKind.Group;
    public Thickness Indent => new(Depth * 20 + (HasTree && !IsGroup ? 24 : 0), 0, 0, 0);
    public string Chevron => IsOpen ? "\uE70D" : "\uE76C";
    public string FoldName => $"{(IsOpen ? "Close" : "Open")} {Object.Name}";
    // UI Automation reads the name of a row from here.
    public override string ToString() => BuildsTip.Length > 0 ? $"{Object.Name}. {BuildsTip}" : Object.Name;
}

/// <summary>
/// The object list under a navigator. Shows Objects top first (the reverse of their drawing order), with the objects of a group under it.
/// Ctrl and Shift select several rows, Left and Right close and open a group, and a drag changes the order or the group.
/// Buttons (AutomationIds ObjForward, ObjBackward, ObjGroup, ObjDelete) work on all that is selected.
/// Requires: EditorCanvas.Connect gives it the selection of the editor.
/// </summary>
public sealed partial class ObjectList : UserControl
{
    public static readonly DependencyProperty ObjectsProperty = DependencyProperty.Register(nameof(Objects), typeof(ObservableCollection<CanvasObject>), typeof(ObjectList), new PropertyMetadata(null, (d, _) => ((ObjectList)d).OnObjectsChanged()));

    public ObservableCollection<CanvasObject>? Objects { get => (ObservableCollection<CanvasObject>?)GetValue(ObjectsProperty); set => SetValue(ObjectsProperty, value); }

    internal ObjectSelection? Selection
    {
        get;
        set
        {
            if (field is not null) field.Changed -= ShowSelection;
            field = value;
            if (field is not null) field.Changed += ShowSelection;
            ShowSelection();
        }
    }

    /// <summary>The rows, top first. Rebuilt when Objects changes, because ListView has no reversed view.</summary>
    readonly ObservableCollection<ObjectRow> _rows = [];
    /// <summary>The groups that show no objects.</summary>
    readonly HashSet<string> _closed = [];
    ObservableCollection<CanvasObject>? _watched;
    /// <summary>The list changes by itself now, and not because the user picked a row.</summary>
    bool _syncing;

    public ObjectList()
    {
        InitializeComponent();
        ObjList.ItemsSource = _rows;
        ObjList.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Right && ObjList.SelectedItem is ObjectRow { IsGroup: true } row && row.IsOpen == (e.Key == Windows.System.VirtualKey.Left))
            {
                e.Handled = true;
                Fold(row.Object);
            }
            if (e.Key != Windows.System.VirtualKey.Delete) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) Selection?.Delete();
        };
        ObjList.DragItemsStarting += (_, _) => _syncing = true;
        ObjList.DragItemsCompleted += (_, e) =>
        {
            _syncing = false;
            PutBetween(e.Items.OfType<ObjectRow>().Select(r => r.Object).ToList());
            // The list moved only the rows that were dragged, and not those under a group.
            Rebuild();
        };
        Unloaded += (_, _) => Unwatch();
        // The list watches the library only while it shows, and it can come back with the same objects.
        Loaded += (_, _) => { if (_watched is null && Objects is not null) OnObjectsChanged(); };
        UpdateButtons();
    }

    // Row bindings (x:Bind functions).
    /// <summary>An object that is not on the screens of this list is weak, but it can still be picked.</summary>
    public static double Strength(ShowRule show) => show == ShowRule.Never ? 0.5 : 1;
    public static string EyeGlyph(bool hidden) => hidden ? "\uED1A" : "\uE7B3";
    public static string LockGlyph(bool locked) => locked ? "\uE72E" : "\uE785";
    public static string HideName(string name) => $"Hide {name}";
    public static string LockName(string name) => $"Lock {name}";

    void OnObjectsChanged()
    {
        Unwatch();
        _watched = Objects;
        if (_watched is not null)
        {
            _watched.CollectionChanged += OnCollectionChanged;
            // An edit can say where an object shows, and so what a delete can do. It can also change only the group of an object.
            UndoStack.Edit.Changed += Rebuild;
        }
        Rebuild();
    }

    void Unwatch()
    {
        if (_watched is not null) { _watched.CollectionChanged -= OnCollectionChanged; UndoStack.Edit.Changed -= Rebuild; }
        _watched = null;
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    /// <summary>Tells the selection between which rows the dragged ones are now.</summary>
    void PutBetween(List<CanvasObject> dragged)
    {
        if (Selection is not { } s || dragged.Count == 0) return;
        var tree = s.Tree;
        var mine = dragged.SelectMany(tree.Under).ToHashSet();
        int at = _rows.ToList().FindIndex(r => dragged.Contains(r.Object));
        if (at < 0) return;
        var above = _rows.Take(at).LastOrDefault(r => !mine.Contains(r.Object));
        s.Drop(dragged, above?.Object, above?.IsOpen == true, _rows.Skip(at).FirstOrDefault(r => !mine.Contains(r.Object))?.Object);
    }

    void OnFold(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { Tag: ObjectRow row }) Fold(row.Object); }

    void Fold(CanvasObject group)
    {
        // What is selected must have a row, so a group that closes takes the selection.
        if (_closed.Add(group.GroupKey)) { if (Selection is { } s && s.Open.Contains(group)) s.Only(group); }
        else _closed.Remove(group.GroupKey);
        Rebuild();
    }

    List<ObjectRow> Rows()
    {
        var tree = new ObjectTree(Objects ?? []);
        bool has = tree.All.Any(o => o.Kind == CanvasKind.Group);
        var builds = SlideBuilds.Of(Objects ?? []);
        return Of(null, 0).ToList();
        IEnumerable<ObjectRow> Of(CanvasObject? group, int depth) => tree.Kids(group).Reverse().SelectMany(o =>
        {
            bool open = o.Kind == CanvasKind.Group && !_closed.Contains(o.GroupKey);
            var clicks = builds.ClicksOf(o.Whole);
            var row = new[] { new ObjectRow(o, depth, has, open, clicks.In, clicks.Out) };
            return open ? row.Concat(Of(o, depth + 1)) : row;
        });
    }

    void Rebuild()
    {
        if (_syncing) return;
        var next = Rows();
        if (!next.SequenceEqual(_rows))
        {
            _syncing = true;
            _rows.Clear();
            foreach (var o in next) _rows.Add(o);
            _syncing = false;
        }
        ShowSelection();
    }

    /// <summary>Selects the rows of the selected objects.</summary>
    void ShowSelection()
    {
        if (_syncing) return;
        if (Selection is { } s && s.Open.Count(g => _closed.Remove(g.GroupKey)) > 0) { Rebuild(); return; }
        var want = _rows.Where(r => Selection?.Contains(r.Object) == true).ToHashSet();
        if (!want.SetEquals(ObjList.SelectedItems.OfType<ObjectRow>()))
        {
            _syncing = true;
            ObjList.SelectedItems.Clear();
            foreach (var o in want) ObjList.SelectedItems.Add(o);
            _syncing = false;
        }
        UpdateButtons();
    }

    void OnPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || Selection is not { } s) return;
        var picked = ObjList.SelectedItems.OfType<ObjectRow>().Select(r => r.Object).ToHashSet();
        s.Set(s.All.Where(picked.Contains).Concat(e.AddedItems.OfType<ObjectRow>().Select(r => r.Object)));
    }

    void UpdateButtons()
    {
        ObjForward.IsEnabled = ObjBackward.IsEnabled = ObjGroup.IsEnabled = Selection?.CanGroup == true;
        ObjDelete.IsEnabled = Selection?.CanDelete == true;
    }

    void OnHide(object sender, RoutedEventArgs e) { if (sender is ToggleButton { Tag: ObjectRow row } t) Selection?.Flag(new[] { row.Object }, hide: t.IsChecked == true); }
    void OnLock(object sender, RoutedEventArgs e) { if (sender is ToggleButton { Tag: ObjectRow row } t) Selection?.Flag(new[] { row.Object }, locks: t.IsChecked == true); }
    void OnGroup(object sender, RoutedEventArgs e) => Selection?.Group();
    void OnForward(object sender, RoutedEventArgs e) => Selection?.Order(true, false);
    void OnBackward(object sender, RoutedEventArgs e) => Selection?.Order(false, false);
    void OnDelete(object sender, RoutedEventArgs e) => Selection?.Delete();
}
