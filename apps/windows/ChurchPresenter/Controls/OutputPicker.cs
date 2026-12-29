using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Shapes;

namespace ChurchPresenter.Controls;

/// <summary>
/// The list of places where a screen can show. Each display has a small map with its place among the others, because two displays
/// often have the same name. A display that is in use says by which screen, since the choice takes it from that screen.
/// </summary>
static class OutputPicker
{
    public static ScreenOutput On(Display d) => new(Guid.CreateVersion7(), OutputKind.Display, d.Id, d.Name);

    /// <summary>A flyout that reads the displays each time it opens. Pick gets null for "no output yet".</summary>
    public static Flyout Make(Func<Screen?> owner, bool offerNone, Action<ScreenOutput?> pick, bool offerWindow = true)
    {
        var res = Application.Current.Resources;
        var list = new ListView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true, MinWidth = 340 };
        AutomationProperties.SetName(list, "Outputs");
        var flyout = new Flyout { Content = list, Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft, FlyoutPresenterStyle = (Style)res["PickerFlyoutPresenterStyle"] };
        list.ItemClick += (_, e) => { flyout.Hide(); pick((ScreenOutput?)((FrameworkElement)e.ClickedItem).Tag); };
        flyout.Opening += (_, _) =>
        {
            list.Items.Clear();
            var here = App.Window is { } w ? Displays.Of(w.AppWindow) : null;
            var mine = owner();
            void Add(FrameworkElement picture, string name, string about, ScreenOutput? output, string id, bool enabled = true)
            {
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = name });
                if (about.Length > 0) text.Children.Add(new TextBlock { Text = about, Style = (Style)res["SecondaryCaptionTextStyle"] });
                var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 8, 0, 8), Tag = output, ColumnDefinitions = { new() { Width = new GridLength(80) }, new() } };
                row.Children.Add(picture);
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                var item = new ListViewItem { Content = row, IsEnabled = enabled };
                AutomationProperties.SetName(item, about.Length > 0 ? $"{name}, {about}" : name);
                AutomationProperties.SetAutomationId(item, id);
                list.Items.Add(item);
            }
            foreach (var d in Displays.All)
            {
                var user = LiveState.Current.ScreenOn(d.Id);
                var use = user is null ? d == here ? " · this window is here" : "" : user == mine ? " · has this screen now" : $" · takes it from {user.Name}";
                Add(Map(d), $"Display {d.Number} · {d.Name}", d.Size + use, On(d), $"OutputDisplay{d.Number}", user is null || user != mine);
            }
            if (offerWindow) Add(Icon("\uE737"), "Window", "To rehearse without a second display", new(Guid.CreateVersion7(), OutputKind.Window), "OutputWindow");
            if (offerNone) Add(Icon("\uE8BB"), "No output yet", "Choose a display later", null, "OutputNone");
        };
        return flyout;
    }

    static FontIcon Icon(string glyph) => new() { Glyph = glyph, FontSize = 20 };

    /// <summary>All displays to scale, with one of them filled.</summary>
    public static Canvas Map(Display one)
    {
        const double w = 72, h = 36;
        int left = Displays.All.Min(d => d.Bounds.X), top = Displays.All.Min(d => d.Bounds.Y);
        double wide = Displays.All.Max(d => d.Bounds.X + d.Bounds.Width) - left, high = Displays.All.Max(d => d.Bounds.Y + d.Bounds.Height) - top;
        double k = Math.Min(w / wide, h / high);
        var map = new Canvas { Width = wide * k, Height = high * k, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var d in Displays.All)
        {
            var r = new Rectangle { Width = Math.Max(2, d.Bounds.Width * k - 2), Height = Math.Max(2, d.Bounds.Height * k - 2), Style = (Style)Application.Current.Resources[d == one ? "MapThisDisplayStyle" : "MapDisplayStyle"] };
            Canvas.SetLeft(r, (d.Bounds.X - left) * k + 1);
            Canvas.SetTop(r, (d.Bounds.Y - top) * k + 1);
            map.Children.Add(r);
        }
        return map;
    }
}
