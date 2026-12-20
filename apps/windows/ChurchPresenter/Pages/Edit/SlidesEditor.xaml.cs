using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

public sealed partial class SlidesEditor : UserControl, IEditorView
{
    public SlidesEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Slides;
    }

    public void Activated() { }
}
