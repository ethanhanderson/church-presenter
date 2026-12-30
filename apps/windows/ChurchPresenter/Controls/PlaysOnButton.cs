using ChurchPresenter.Data;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The outputs that a source or an audio input plays on: the button names them, and its flyout has a check box for each one. It stays open,
/// because a source can play on several.
/// </summary>
static class PlaysOnButton
{
    /// <param name="who">The name of the source, for a screen reader.</param>
    /// <param name="get">The keys that are chosen now; null for Main alone.</param>
    public static DropDownButton Make(string who, Func<IReadOnlyList<string>?> get, Action<IReadOnlyList<string>> set)
    {
        var button = new DropDownButton { MinWidth = 160, MaxWidth = 260, HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(button, "PlaysOn");
        var words = new TextBlock { TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis };
        button.Content = words;
        void Name()
        {
            words.Text = AudioSetup.Current.NamesOf(get());
            AutomationProperties.SetName(button, $"{who} plays on {words.Text}");
        }
        var panel = new StackPanel { MinWidth = 180 };
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) =>
        {
            panel.Children.Clear();
            foreach (var o in AudioSetup.Current.Outputs.Where(o => o.TakesSources))
            {
                var box = new CheckBox { Content = o.Title, IsChecked = AudioSetup.Current.On(get()).Contains(o) };
                AutomationProperties.SetAutomationId(box, "PlaysOnOutput");
                box.Click += (_, _) => { set(With(get(), o, box.IsChecked == true)); Name(); };
                panel.Children.Add(box);
            }
        };
        button.Flyout = flyout;
        Name();
        return button;
    }

    /// <summary>The keys with this output, or without it. A key that no output has now stays.</summary>
    public static IReadOnlyList<string> With(IReadOnlyList<string>? keys, AudioOutput output, bool on)
    {
        var rest = (keys ?? AudioSetup.OnMain).Where(k => k != output.Key);
        return (on ? output.IsMain ? rest.Prepend(output.Key) : rest.Append(output.Key) : rest).ToArray();
    }
}
