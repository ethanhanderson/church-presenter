using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The object list under a navigator. Shows Objects top first (the reverse of their drawing order).
/// Buttons (AutomationIds ObjForward, ObjBackward, ObjDelete) reorder or delete the selected object through UndoStack.Edit.
/// The words object of a slide (IsSlideText) cannot be deleted.
/// Ensures: SelectionChanged is raised when the user picks a row; setting SelectedObject in code selects the row silently.
/// </summary>
public sealed partial class ObjectList : UserControl
{
    public static readonly DependencyProperty ObjectsProperty = DependencyProperty.Register(nameof(Objects), typeof(ObservableCollection<CanvasObject>), typeof(ObjectList), new PropertyMetadata(null, (d, _) => ((ObjectList)d).OnObjectsChanged()));
    public static readonly DependencyProperty SelectedObjectProperty = DependencyProperty.Register(nameof(SelectedObject), typeof(CanvasObject), typeof(ObjectList), new PropertyMetadata(null, (d, _) => ((ObjectList)d).ShowSelection()));

    public ObservableCollection<CanvasObject>? Objects { get => (ObservableCollection<CanvasObject>?)GetValue(ObjectsProperty); set => SetValue(ObjectsProperty, value); }
    public CanvasObject? SelectedObject { get => (CanvasObject?)GetValue(SelectedObjectProperty); set => SetValue(SelectedObjectProperty, value); }

    public event EventHandler<CanvasObject?>? SelectionChanged;

    /// <summary>The rows, top first. Rebuilt when Objects changes, because ListView has no reversed view.</summary>
    readonly ObservableCollection<CanvasObject> _rows = [];
    ObservableCollection<CanvasObject>? _watched;
    bool _syncing;

    public ObjectList()
    {
        InitializeComponent();
        ObjList.ItemsSource = _rows;
        ObjList.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Delete) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown && SelectedObject is { IsLocked: false }) DeleteSelected();
        };
        Unloaded += (_, _) => Unwatch();
        UpdateButtons();
    }

    // Row bindings (x:Bind functions).
    public static string EyeGlyph(bool hidden) => hidden ? "\uED1A" : "\uE7B3";
    public static string LockGlyph(bool locked) => locked ? "\uE72E" : "\uE785";
    public static string HideName(string name) => $"Hide {name}";
    public static string LockName(string name) => $"Lock {name}";

    void OnObjectsChanged()
    {
        Unwatch();
        _watched = Objects;
        if (_watched is not null) _watched.CollectionChanged += OnCollectionChanged;
        Rebuild();
    }

    void Unwatch()
    {
        if (_watched is not null) _watched.CollectionChanged -= OnCollectionChanged;
        _watched = null;
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    void Rebuild()
    {
        _syncing = true;
        _rows.Clear();
        if (Objects is not null) foreach (var o in Objects.Reverse()) _rows.Add(o);
        _syncing = false;
        ShowSelection();
    }

    /// <summary>Selects the row of SelectedObject without raising SelectionChanged.</summary>
    void ShowSelection()
    {
        _syncing = true;
        ObjList.SelectedItem = SelectedObject is { } o && _rows.Contains(o) ? o : null;
        _syncing = false;
        UpdateButtons();
    }

    void OnPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var o = ObjList.SelectedItem as CanvasObject;
        SelectedObject = o;
        RaiseSelection(o);
    }

    void UpdateButtons()
    {
        var o = SelectedObject;
        bool has = o is not null && Objects is not null && Objects.Contains(o);
        ObjForward.IsEnabled = has;
        ObjBackward.IsEnabled = has;
        ObjDelete.IsEnabled = has && !o!.IsSlideText;
    }

    void OnForward(object sender, RoutedEventArgs e) => Reorder(+1, "Bring forward");
    void OnBackward(object sender, RoutedEventArgs e) => Reorder(-1, "Send backward");

    /// <summary>Moves the selected object by one place in the drawing order; the last place is the top.</summary>
    void Reorder(int delta, string name)
    {
        if (SelectedObject is not { } o || Objects is not { } list) return;
        int from = list.IndexOf(o), to = Math.Clamp(from + delta, 0, list.Count - 1);
        if (from < 0 || from == to) return;
        UndoStack.Edit.Do($"{name} {o.Name}", () => list.Move(from, to), () => list.Move(to, from));
    }

    void OnDelete(object sender, RoutedEventArgs e) => DeleteSelected();

    /// <summary>Deletes the selected object in one undo step. The words object stays.</summary>
    internal void DeleteSelected()
    {
        if (SelectedObject is not { IsSlideText: false } o || Objects is not { } list) return;
        int at = list.IndexOf(o);
        if (at < 0) return;
        UndoStack.Edit.Do($"Delete {o.Name}", () => Remove(list, o), () => Restore(list, o, at));
    }

    void Remove(ObservableCollection<CanvasObject> list, CanvasObject o)
    {
        list.Remove(o);
        if (!ReferenceEquals(SelectedObject, o)) return;
        SelectedObject = null;
        RaiseSelection(null);
    }

    void Restore(ObservableCollection<CanvasObject> list, CanvasObject o, int at)
    {
        list.Insert(Math.Min(at, list.Count), o);
        SelectedObject = o;
        RaiseSelection(o);
    }

    void RaiseSelection(CanvasObject? o) => SelectionChanged?.Invoke(this, o);
}
