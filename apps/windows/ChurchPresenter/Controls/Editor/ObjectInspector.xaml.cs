using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Shape and Text tabs for one CanvasObject. Each field writes the object at once (the canvas redraws from the object's
/// change notifications) and records one undo step in UndoStack.Edit when the edit is committed.
/// A locked object shows its values read-only. AutomationIds: InsShapeTab, InsTextTab, InsX, InsY, InsW, InsH, InsRotation,
/// InsOpacity, InsRadius, InsFill, InsWords, InsFont, InsSize, InsBold, InsAlign, InsColor, InsCaps, InsFit, InsShadow, InsStroke.
/// </summary>
public sealed partial class ObjectInspector : UserControl
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(nameof(Target), typeof(CanvasObject), typeof(ObjectInspector), new PropertyMetadata(null));
    public CanvasObject? Target { get => (CanvasObject?)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    /// <summary>Shows the Text tab (0 Shape, 1 Text).</summary>
    public int SelectedTab { get; set; }

    /// <summary>When false, the Words box is hidden (theme slides, whose words are sample text).</summary>
    public bool ShowWords { get; set; } = true;

    public ObjectInspector() => InitializeComponent();
}
