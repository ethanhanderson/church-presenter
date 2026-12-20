using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

public sealed partial class PropsEditor : UserControl, IEditorView
{
    public PropsEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Props;
    }

    public void Activated() { }
}
