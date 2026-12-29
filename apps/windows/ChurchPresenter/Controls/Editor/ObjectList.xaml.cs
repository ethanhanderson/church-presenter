using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The object list under a navigator. Shows Objects top first (the reverse of their drawing order). Ctrl and Shift select several rows,
/// and a drag changes the order. Buttons (AutomationIds ObjForward, ObjBackward, ObjDelete) work on all that is selected.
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
    readonly ObservableCollection<CanvasObject> _rows = [];
    ObservableCollection<CanvasObject>? _watched;
    /// <summary>The list changes by itself now, and not because the user picked a row.</summary>
    bool _syncing;

    public ObjectList()
    {
        InitializeComponent();
        ObjList.ItemsSource = _rows;
        ObjList.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Delete) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) Selection?.Delete();
        };
        ObjList.DragItemsStarting += (_, _) => _syncing = true;
        ObjList.DragItemsCompleted += (_, _) =>
        {
            _syncing = false;
            if (Objects is { } all && _rows.Count == all.Count) Selection?.Arrange("Change the order", _rows.Reverse().ToList());
            ShowSelection();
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
            // An edit can say where an object shows, and so what a delete can do.
            UndoStack.Edit.Changed += UpdateButtons;
        }
        Rebuild();
    }

    void Unwatch()
    {
        if (_watched is not null) { _watched.CollectionChanged -= OnCollectionChanged; UndoStack.Edit.Changed -= UpdateButtons; }
        _watched = null;
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    void Rebuild()
    {
        var next = Objects?.Reverse().ToList() ?? [];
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
        var want = _rows.Where(o => Selection?.Contains(o) == true).ToHashSet();
        if (!want.SetEquals(ObjList.SelectedItems.OfType<CanvasObject>()))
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
        var picked = ObjList.SelectedItems.OfType<CanvasObject>().ToHashSet();
        s.Set(s.All.Where(picked.Contains).Concat(e.AddedItems.OfType<CanvasObject>()));
    }

    void UpdateButtons()
    {
        var free = Selection?.Free ?? [];
        ObjForward.IsEnabled = ObjBackward.IsEnabled = free.Count > 0;
        ObjDelete.IsEnabled = Selection?.CanDelete == true;
    }

    void OnForward(object sender, RoutedEventArgs e) => Selection?.Order(true, false);
    void OnBackward(object sender, RoutedEventArgs e) => Selection?.Order(false, false);
    void OnDelete(object sender, RoutedEventArgs e) => Selection?.Delete();
}
