using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Controls;

/// <summary>
/// The alerts about the app and the show, at the right end of the title bar. It shows what <see cref="Alerts"/> has, which is only what
/// asks for an action or a check, and changes nothing by itself. Ensures: the button has the color of the worst alert and a number when there
/// are more, and its name for a screen reader has the title of each one. An alert that changes while the flyout is open keeps its
/// place and the focus.
/// </summary>
public sealed partial class StatusButton : UserControl
{
    readonly Dictionary<string, InfoBar> _bars = [];

    public StatusButton()
    {
        InitializeComponent();
        Alerts.Changed += Show;
        Show();
    }

    /// <summary>The window closes, so nothing outside holds this any more.</summary>
    public void Stop() => Alerts.Changed -= Show;

    /// <summary>There is room for the words of the worst alert. Without them, the color, the icon and the number stay.</summary>
    public bool IsWide { get; set { if (field == value) return; field = value; Show(); } } = true;

    public void OpenPanel() => Panel.ShowAt(Open);

    void Show()
    {
        var all = Alerts.All;
        var first = all.FirstOrDefault();
        var (fill, icon, text, glyph) = first?.Level switch
        {
            AlertLevel.Error => ("ErrorFillStyle", "OnAlertIconStyle", "OnAlertTextStyle", "\uEB90"),
            AlertLevel.Warning => ("WarningFillStyle", "OnAlertIconStyle", "OnAlertTextStyle", "\uE814"),
            _ => ("", "SecondaryIconStyle", "BodyTextBlockStyle", "\uEA8F"),
        };
        Style Of(string key) => (Style)(Resources.TryGetValue(key, out var own) ? own : Application.Current.Resources[key]);
        (Fill.Style, Icon.Style, Icon.Glyph) = (fill.Length > 0 ? Of(fill) : null, Of(icon), glyph);
        Words.Style = More.Style = Of(text);
        (Words.Text, Words.Visibility) = (first?.Short ?? "", Ui.Vis(first is not null && IsWide));
        (More.Text, More.Visibility) = (IsWide ? $"+{all.Count - 1}" : $"{all.Count}", Ui.Vis(all.Count > 1));
        var name = all.Count == 0 ? "Status: nothing needs your attention" : $"Status: {(all.Count == 1 ? "1 alert" : $"{all.Count} alerts")}. {string.Join(". ", all.Select(a => a.Title))}";
        AutomationProperties.SetName(Open, name);
        ToolTipService.SetToolTip(Open, name);
        if (Panel.IsOpen) Fit(all);
    }

    void OnOpening(object? sender, object e) => Fit(Alerts.All);
    void OnClosed(object? sender, object e) { _bars.Clear(); Bars.Children.Clear(); }

    /// <summary>One bar for each alert. A bar that is there already only gets the new words.</summary>
    void Fit(IReadOnlyList<Alert> all)
    {
        (Nothing.Visibility, Bars.Visibility) = (Ui.Vis(all.Count == 0), Ui.Vis(all.Count > 0));
        foreach (var key in _bars.Keys.Where(k => !all.Any(a => a.Key == k)).ToList()) { Bars.Children.Remove(_bars[key]); _bars.Remove(key); }
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            if (!_bars.TryGetValue(a.Key, out var bar)) _bars[a.Key] = bar = Bar(a.Key);
            if (i >= Bars.Children.Count || Bars.Children[i] != bar) { Bars.Children.Remove(bar); Bars.Children.Insert(i, bar); }
            bar.Severity = a.Level switch { AlertLevel.Error => InfoBarSeverity.Error, _ => InfoBarSeverity.Warning };
            (bar.Title, bar.Message, bar.IsClosable, bar.IsOpen) = (a.Title, a.Message, a.Close is not null, true);
            var texts = a.Actions.Select(x => x.Text).ToList();
            if (bar.Tag is List<string> had && had.SequenceEqual(texts)) continue;
            bar.Tag = texts;
            bar.ActionButton = texts.Count == 0 ? null : Act(new Button { Content = texts[0] }, a.Key, 0);
            var links = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(-12, -4, 0, 8) };
            for (int n = 1; n < texts.Count; n++) links.Children.Add(Act(new HyperlinkButton { Content = texts[n] }, a.Key, n));
            bar.Content = texts.Count > 1 ? links : null;
        }
    }

    static InfoBar Bar(string key)
    {
        var bar = new InfoBar();
        AutomationProperties.SetAutomationId(bar, $"Alert-{key}");
        bar.CloseButtonClick += (_, _) => Now(key)?.Close?.Invoke();
        // One that stays with other words, such as the next problem of the library, is open again.
        bar.Closed += (_, _) => bar.IsOpen = Now(key) is not null;
        return bar;
    }

    T Act<T>(T button, string key, int n) where T : Microsoft.UI.Xaml.Controls.Primitives.ButtonBase
    {
        AutomationProperties.SetAutomationId(button, $"AlertAction-{key}-{n}");
        button.Click += (_, _) =>
        {
            if (Now(key) is not { } a || n >= a.Actions.Length) return;
            if (a.Actions[n].Leaves) Panel.Hide();
            a.Actions[n].Do();
        };
        return button;
    }

    /// <summary>A button can be older than the alert that it is for.</summary>
    static Alert? Now(string key) => Alerts.All.FirstOrDefault(a => a.Key == key);

    void OnPointer(object sender, PointerRoutedEventArgs e) => Fill.Opacity = 0.9;
    void OnPointerGone(object sender, PointerRoutedEventArgs e) => Fill.Opacity = 1;
}
