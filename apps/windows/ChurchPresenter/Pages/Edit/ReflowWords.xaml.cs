using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// One slide on the left of Reflow. Heading is the group name where a run of the group starts, else null. Plays counts how often the
/// arrangement plays the group. LeftOut is true for the first slide that the arrangement does not play.
/// </summary>
public sealed partial record ReflowRow(Slide Slide, string? Heading, int Plays, bool LeftOut);

/// <summary>
/// The words of one slide in a text box. Reflow has one for each slide near the view and uses it again for another slide when the
/// operator scrolls, so ask it for its Slide at the moment of an event.
/// </summary>
public sealed partial class ReflowWords : UserControl
{
    public ReflowWords()
    {
        InitializeComponent();
        OnColor(More.Resources, "Button");
        OnColor(Box.Resources, "TextControl");
        Box.GotFocus += (_, _) => VisualStateManager.GoToState(this, "Editing", false);
        Box.LostFocus += (_, _) => VisualStateManager.GoToState(this, "Rest", false);
    }

    /// <summary>The slide that the box edits now.</summary>
    public Slide Slide { get; private set; } = null!;

    /// <summary>True after the editor put its handlers on this row.</summary>
    public bool IsHooked { get; set; }

    /// <summary>Shows a slide. With no words, the text in the box stays as it is, with its caret.</summary>
    public void Show(ReflowRow row, bool isFirst, string? words, double textSize)
    {
        var slide = row.Slide;
        bool other = !ReferenceEquals(Slide, slide);
        Slide = slide;
        var color = SlideItem.Readable(slide.GroupColor);
        // Rows are 4 px apart, and a group is 20 px after the one before it.
        Root.Margin = new Thickness(0, isFirst || row.Heading is null ? 0 : 16, 0, 0);
        LeftOut.Visibility = row.LeftOut ? Visibility.Visible : Visibility.Collapsed;
        Heading.Visibility = row.Heading is null ? Visibility.Collapsed : Visibility.Visible;
        Dot.Fill = NumberCell.Background = new SolidColorBrush(color);
        GroupName.Text = row.Heading ?? "";
        Plays.Visibility = row.Plays > 1 ? Visibility.Visible : Visibility.Collapsed;
        Plays.Text = $"×{row.Plays}";
        AutomationProperties.SetName(Plays, $"Plays {row.Plays} times");
        Card.Background = new SolidColorBrush(SlideItem.Shade(color));
        Number.Text = slide.NumberText;
        SlideLabel.Text = slide.IsEnabled ? slide.SlideLabel : slide.SlideLabel.Length == 0 ? "disabled" : $"{slide.SlideLabel} · disabled";
        SlideLabel.Visibility = SlideLabel.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetAutomationId(More, $"ReflowSlideMenu{slide.Number}");
        AutomationProperties.SetName(More, $"Slide {slide.Number} options");
        AutomationProperties.SetAutomationId(Box, $"ReflowSlide{slide.Number}");
        AutomationProperties.SetName(Box, $"Slide {slide.Number}, {slide.Group}");
        Box.FontSize = textSize;
        if (words is not null && Words is var old && old != words)
        {
            // An undo changes the words under the caret. The caret goes to the end of the change, and not to the start of the box.
            int most = Math.Min(old.Length, words.Length), head = 0, tail = 0;
            while (head < most && old[head] == words[head]) head++;
            while (tail < most - head && old[^(tail + 1)] == words[^(tail + 1)]) tail++;
            Box.Text = words;
            if (!other) Box.SelectionStart = words.Length - tail;
        }
        // Ctrl+Z in the box must not bring back the words of the slide that it had before.
        if (other) Box.ClearUndoRedoHistory();
    }

    /// <summary>The text in the box, with the line ends of slides.</summary>
    public string Words => Box.Text.Replace("\r\n", "\n").Replace('\r', '\n');

    static readonly SolidColorBrush White = new(Microsoft.UI.Colors.White);
    static readonly SolidColorBrush Clear = new(Microsoft.UI.Colors.Transparent);
    static readonly SolidColorBrush Hover = new(Windows.UI.Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush Press = new(Windows.UI.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush Hint = new(Windows.UI.Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF));

    /// <summary>
    /// White text and see-through fills for a control that sits on a group color, like the Show page's Table text.
    /// Only the rest, hover and press states change: a focused text box keeps the theme's field colors, so the box being
    /// edited reads as a normal field. Requires: called before the control applies its template.
    /// </summary>
    static void OnColor(ResourceDictionary r, string prefix)
    {
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            r[$"{prefix}Foreground{state}"] = White;
            r[$"{prefix}Background{state}"] = state switch { "PointerOver" => Hover, "Pressed" => Press, _ => Clear };
            r[$"{prefix}BorderBrush{state}"] = state == "PointerOver" ? Hover : Clear;
        }
        if (prefix == "TextControl") r["TextControlPlaceholderForeground"] = Hint;
    }
}
