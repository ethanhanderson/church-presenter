using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The shared editing canvas. Set Objects and Backdrop; read and set SelectedObject.
/// A click on an unlocked, visible object selects it; a click on empty frame clears the selection.
/// Ensures: the canvas redraws when Objects changes, when any object's property changes, and when SelectedObject changes.
/// Hidden objects are not drawn; locked objects are drawn but cannot be picked.
/// </summary>
public sealed partial class EditorCanvas : UserControl
{
    public static readonly DependencyProperty ObjectsProperty = DependencyProperty.Register(nameof(Objects), typeof(IList<CanvasObject>), typeof(EditorCanvas), new PropertyMetadata(null, (d, _) => ((EditorCanvas)d).OnObjectsChanged()));
    public static readonly DependencyProperty SelectedObjectProperty = DependencyProperty.Register(nameof(SelectedObject), typeof(CanvasObject), typeof(EditorCanvas), new PropertyMetadata(null, (d, _) => ((EditorCanvas)d).Redraw()));
    public static readonly DependencyProperty BackdropProperty = DependencyProperty.Register(nameof(Backdrop), typeof(Brush), typeof(EditorCanvas), new PropertyMetadata(null, (d, e) => ((EditorCanvas)d).Frame.Background = (Brush?)e.NewValue));
    public static readonly DependencyProperty ShowSafeAreaProperty = DependencyProperty.Register(nameof(ShowSafeArea), typeof(bool), typeof(EditorCanvas), new PropertyMetadata(false, (d, e) => ((EditorCanvas)d).SafeArea.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    public IList<CanvasObject>? Objects { get => (IList<CanvasObject>?)GetValue(ObjectsProperty); set => SetValue(ObjectsProperty, value); }
    public CanvasObject? SelectedObject { get => (CanvasObject?)GetValue(SelectedObjectProperty); set => SetValue(SelectedObjectProperty, value); }
    /// <summary>What the frame shows behind the objects: the slide background, a checkerboard or a preview slide.</summary>
    public Brush? Backdrop { get => (Brush?)GetValue(BackdropProperty); set => SetValue(BackdropProperty, value); }
    public bool ShowSafeArea { get => (bool)GetValue(ShowSafeAreaProperty); set => SetValue(ShowSafeAreaProperty, value); }

    /// <summary>Raised when a click on the canvas changes the selection (not when SelectedObject is set in code).</summary>
    public event EventHandler<CanvasObject?>? SelectionChanged;

    /// <summary>Optional element drawn under the objects, inside the frame, such as a live slide behind a prop.</summary>
    public UIElement? Underlay { get => null; set => throw new NotImplementedException(); }

    public EditorCanvas() => InitializeComponent();

    void OnObjectsChanged() => throw new NotImplementedException();
    /// <summary>Rebuilds the drawn objects and the selection outline.</summary>
    public void Redraw() { }
    void RaiseSelection(CanvasObject? o) => SelectionChanged?.Invoke(this, o);
}
