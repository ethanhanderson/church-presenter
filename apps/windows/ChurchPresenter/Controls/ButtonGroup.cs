using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// A button group: native toggle buttons side by side, one selected, in the active (accent) state. Each button keeps its
/// native border, but a shared edge is drawn by one button only, so no two strokes stack: by the selected button when it
/// is one of the pair (its accent edge shows), else by the left one. A click on the selected button keeps it selected,
/// as in a radio group. Children are ToggleButtons; their own Click handlers still run.
/// Ensures: exactly the button at SelectedIndex is checked.
/// </summary>
public sealed partial class ButtonGroup : StackPanel
{
    int _selected;
    bool _enabled = true;

    public ButtonGroup()
    {
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///Styles/ButtonGroup.xaml") });
        Loaded += (_, _) => Join();
    }

    /// <summary>Raised after a click selects another button. Setting SelectedIndex does not raise it.</summary>
    public event EventHandler? SelectionChanged;

    public int SelectedIndex
    {
        get => _selected;
        set { _selected = value; Paint(); }
    }

    /// <summary>Turns every button in the group on or off. A panel has no IsEnabled of its own.</summary>
    public bool IsEnabled
    {
        get => _enabled;
        set { _enabled = value; Paint(); }
    }

    List<ToggleButton> Buttons => Children.OfType<ToggleButton>().ToList();

    void Join()
    {
        foreach (var b in Buttons)
        {
            b.Click -= OnClick;
            b.Click += OnClick;
        }
        Paint();
    }

    void OnClick(object sender, RoutedEventArgs e)
    {
        int index = Buttons.IndexOf((ToggleButton)sender);
        bool changed = index != _selected;
        _selected = index;
        Paint();
        if (changed) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    void Paint()
    {
        var buttons = Buttons;
        int last = buttons.Count - 1;
        for (int i = 0; i <= last; i++)
        {
            var b = buttons[i];
            bool first = i == 0, end = i == last, selected = i == _selected;
            b.IsChecked = selected;
            b.IsEnabled = _enabled;
            double left = first || selected ? 1 : 0;
            double right = end || selected || i + 1 != _selected ? 1 : 0;
            b.BorderThickness = new Thickness(left, 1, right, 1);
            b.CornerRadius = new CornerRadius(first ? 4 : 0, end ? 4 : 0, end ? 4 : 0, first ? 4 : 0);
        }
    }
}
