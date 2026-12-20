using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The object list under a navigator. Shows Objects top first (the reverse of their drawing order).
/// Buttons (AutomationIds ObjForward, ObjBackward, ObjDelete) reorder or delete the selected object through UndoStack.Edit.
/// The words object of a slide (IsSlideText) cannot be deleted.
/// Ensures: SelectionChanged is raised when the user picks a row; setting SelectedObject in code selects the row silently.
/// </summary>
public sealed partial class ObjectList : UserControl
{
    public static readonly DependencyProperty ObjectsProperty = DependencyProperty.Register(nameof(Objects), typeof(ObservableCollection<CanvasObject>), typeof(ObjectList), new PropertyMetadata(null));
    public static readonly DependencyProperty SelectedObjectProperty = DependencyProperty.Register(nameof(SelectedObject), typeof(CanvasObject), typeof(ObjectList), new PropertyMetadata(null));

    public ObservableCollection<CanvasObject>? Objects { get => (ObservableCollection<CanvasObject>?)GetValue(ObjectsProperty); set => SetValue(ObjectsProperty, value); }
    public CanvasObject? SelectedObject { get => (CanvasObject?)GetValue(SelectedObjectProperty); set => SetValue(SelectedObjectProperty, value); }

    public event EventHandler<CanvasObject?>? SelectionChanged;

    public ObjectList() => InitializeComponent();

    void RaiseSelection(CanvasObject? o) => SelectionChanged?.Invoke(this, o);
}
