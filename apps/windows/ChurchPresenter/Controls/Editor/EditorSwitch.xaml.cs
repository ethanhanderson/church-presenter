using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>Shows which view of a presentation is open; a pick raises <see cref="Requested"/> for the Edit page to switch.</summary>
public sealed partial class EditorSwitch : UserControl
{
    bool _syncing;
    PresentationView _current;

    /// <summary>Raised when the user picks the other view.</summary>
    public static event Action<PresentationView>? Requested;

    public PresentationView Current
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
            var view = (PresentationView)Bar.Items.IndexOf(Bar.SelectedItem);
            if (view != _current) Requested?.Invoke(view);
        };
    }
}
