using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

public sealed partial class ReflowEditor : UserControl, IEditorView
{
    public ReflowEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Reflow;
    }

    public void Activated() { }
}
