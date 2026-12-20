using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

public sealed partial class StageEditor : UserControl, IEditorView
{
    public StageEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Stage;
    }

    public void Activated() { }

    /// <summary>Selects a stage layout by name.</summary>
    public void OpenLayout(string name) { }
}
