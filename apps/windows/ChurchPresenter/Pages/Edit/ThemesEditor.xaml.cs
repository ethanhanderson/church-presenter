using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

public sealed partial class ThemesEditor : UserControl, IEditorView
{
    public ThemesEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Themes;
    }

    public void Activated() { }
}
