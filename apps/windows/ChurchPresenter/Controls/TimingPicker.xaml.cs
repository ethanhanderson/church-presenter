using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The time that the slides of a presentation stay, or the own time of some slides. Ensures: a change has effect at once, and the whole
/// visit is one undo step.
/// </summary>
public sealed partial class TimingPicker : UserControl
{
    static readonly int[] Usual = [5, 10, 15, 30, 60];

    readonly ServiceItem _item;
    /// <summary>Empty for the time of the whole presentation.</summary>
    readonly IReadOnlyList<Slide> _slides;
    readonly (int Seconds, bool Loops) _before;
    readonly int?[] _own;
    /// <summary>What the buttons stand for: null is the time of the presentation.</summary>
    readonly List<int?> _choices;
    bool _loading;

    TimingPicker(ServiceItem item, IReadOnlyList<Slide> slides)
    {
        _loading = true;
        InitializeComponent();
        (_item, _slides, _before, _own) = (item, slides, (item.Seconds, item.Loops), slides.Select(s => s.Seconds).ToArray());
        TitleText.Text = slides.Count switch { 0 => $"Timing of {item.Title}", 1 => $"Timing of slide {slides[0].Number}", _ => $"Timing of {slides.Count} slides" };
        _choices = [.. slides.Count > 0 ? new int?[] { null, 0 } : new int?[] { 0 }, .. Usual.Select(s => (int?)s)];
        foreach (var choice in _choices)
        {
            var button = new ToggleButton { Content = choice switch { null => "Default", 0 => slides.Count > 0 ? "Wait" : "Off", 60 => "1 min", _ => $"{choice} s" }, Padding = new(8, 5, 8, 6) };
            ToolTipService.SetToolTip(button, choice switch { null => "The time of the presentation", 0 => "The next slide waits for you", _ => null });
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, $"Timing{choice?.ToString() ?? "Default"}");
            Presets.Children.Add(button);
        }
        LoopRow.Visibility = Ui.Vis(slides.Count == 0);
        Load();
    }

    public static void Open(FrameworkElement at, ServiceItem item) => Show(at, new(item, []), null);

    /// <summary>Requires: the slides are of one presentation with words, and there is at least one.</summary>
    public static void Open(FrameworkElement at, IReadOnlyList<Slide> slides, Action? changed = null) => Show(at, new(slides[0].Item, slides), changed);

    static void Show(FrameworkElement at, TimingPicker picker, Action? changed)
    {
        var flyout = new Flyout { Content = picker, Placement = FlyoutPlacementMode.Bottom };
        flyout.Closed += (_, _) => { picker.Finish(); changed?.Invoke(); };
        // A menu item asks: the menu closes first, or it would take this flyout down with it.
        at.DispatcherQueue.TryEnqueue(() => { if (at.XamlRoot is not null) flyout.ShowAt(at); });
    }

    int? Now => _slides.Count == 0 ? _item.Seconds : _slides[0].Seconds;

    void Load()
    {
        _loading = true;
        Presets.SelectedIndex = _choices.IndexOf(Now);
        SecondsBox.Value = Now is > 0 and var n ? n : double.NaN;
        SecondsBox.PlaceholderText = Now is null && _item.Seconds > 0 ? $"{_item.Seconds}" : "Waits for you";
        LoopSwitch.IsOn = _item.Loops;
        LoopSwitch.IsEnabled = LiveState.SecondsOf(_item) > 0;
        int all = LiveState.SecondsOf(_item);
        NoteText.Text = all == 0 ? "Choose a time, and the next slide comes by itself." : $"All slides need {ItemHeader.TimeText(all)}. Next, Previous or a click starts the time again.";
        _loading = false;
    }

    void Give(int? seconds)
    {
        if (_slides.Count == 0) _item.Seconds = seconds ?? 0; else foreach (var s in _slides) s.Seconds = seconds;
        LiveState.Current.NotifyOutput();
        Load();
    }

    void OnPreset(object? sender, EventArgs e) => Give(_choices[Presets.SelectedIndex]);

    void OnSeconds(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_loading) return;
        if (double.IsNaN(e.NewValue)) Load(); else Give((int)Math.Round(e.NewValue));
    }

    void OnLoop(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _item.Loops = LoopSwitch.IsOn;
        LiveState.Current.NotifyOutput();
    }

    void Finish()
    {
        var (before, after) = (_before, (_item.Seconds, _item.Loops));
        var own = _slides.Select(s => s.Seconds).ToArray();
        if (before == after && own.SequenceEqual(_own)) return;
        void Put((int, bool) all, int?[] each)
        {
            (_item.Seconds, _item.Loops) = all;
            for (int i = 0; i < each.Length; i++) _slides[i].Seconds = each[i];
            LiveState.Current.NotifyOutput();
        }
        UndoStack.Edit.Record("Change timing", () => Put(after, own), () => Put(before, _own));
    }
}
