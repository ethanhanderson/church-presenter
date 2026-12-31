using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>
/// A button group: native toggle buttons side by side, one selected, in the active (accent) state. Each button keeps its
/// native border, but a shared edge is drawn by one button only, so no two strokes stack: by the selected button when it
/// is one of the pair (its accent edge shows), else by the left one. A click on the selected button keeps it selected,
/// as in a radio group. Children are ToggleButtons; their own Click handlers still run.
/// Tab stops once, at the selected button. From there the arrow keys, Home and End go through the group, and Space selects. After a click
/// the arrow keys stay free, because on the Show page they take the next slide.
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
        KeyDown += OnKey;
        LostFocus += OnLostFocus;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>A panel tells a screen reader nothing. This one says that the buttons are a group, and its name.</summary>
    sealed partial class Peer(ButtonGroup owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override string GetClassNameCore() => nameof(ButtonGroup);
    }

    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var buttons = Buttons;
        int at = buttons.FindIndex(b => b.FocusState == FocusState.Keyboard);
        if (at < 0) return;
        int to = e.Key switch { VirtualKey.Left or VirtualKey.Up => at - 1, VirtualKey.Right or VirtualKey.Down => at + 1, VirtualKey.Home => 0, VirtualKey.End => buttons.Count - 1, _ => -2 };
        if (to == -2) return;
        // Only a tab stop can get the focus. The tab stop goes back to the selected button when the focus leaves the group.
        var target = buttons[Math.Clamp(to, 0, buttons.Count - 1)];
        target.IsTabStop = true;
        target.Focus(FocusState.Keyboard);
        e.Handled = true;
    }

    void OnLostFocus(object sender, RoutedEventArgs e)
    {
        var buttons = Buttons;
        if (XamlRoot is null || !buttons.Contains(FocusManager.GetFocusedElement(XamlRoot))) MarkTabStop(buttons);
    }

    void MarkTabStop(List<ToggleButton> buttons)
    {
        for (int i = 0; i < buttons.Count; i++) buttons[i].IsTabStop = i == _selected || i == 0 && (_selected < 0 || _selected >= buttons.Count);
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
            AutomationProperties.SetPositionInSet(b, i + 1);
            AutomationProperties.SetSizeOfSet(b, buttons.Count);
            double left = first || selected ? 1 : 0;
            double right = end || selected || i + 1 != _selected ? 1 : 0;
            b.BorderThickness = new Thickness(left, 1, right, 1);
            b.CornerRadius = new CornerRadius(first ? 4 : 0, end ? 4 : 0, end ? 4 : 0, first ? 4 : 0);
        }
        MarkTabStop(buttons);
    }
}
