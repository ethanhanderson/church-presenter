using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>Shows which editor is open; a pick raises <see cref="Requested"/> for the Edit page to switch.</summary>
public sealed partial class EditorSwitch : UserControl
{
    bool _syncing;
    EditorKind _current;

    /// <summary>Raised when the user picks another editor.</summary>
    public static event Action<EditorKind>? Requested;

    public EditorKind Current
    {
        get => _current;
        set { _current = value; _syncing = true; Bar.SelectedItem = Bar.Items[(int)value]; _syncing = false; }
    }

    public EditorSwitch()
    {
        InitializeComponent();
        Bar.SelectionChanged += (_, _) =>
        {
            if (_syncing || Bar.SelectedItem is null) return;
            var kind = (EditorKind)Bar.Items.IndexOf(Bar.SelectedItem);
            if (kind != _current) Requested?.Invoke(kind);
        };
    }
}
