using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>A theme as two pictures: its song slide and its scripture slide.</summary>
public sealed class SetupTheme(Theme theme)
{
    public Theme Theme => theme;
    public string Name => theme.Name;
    public ThemeSlide Song { get; } = ThemeCatalog.MatchKind(theme, ItemKind.Song);
    public ThemeSlide Scripture { get; } = ThemeCatalog.MatchKind(theme, ItemKind.Scripture);
    public override string ToString() => theme.Name;
}

/// <summary>
/// The setup of a new library, one question a step: the content, the displays, the look. Settings opens it again. Ensures: nothing changes
/// before the last button, and a skipped setup does not come back by itself.
/// </summary>
public sealed partial class SetupDialog : ContentDialog
{
    enum Step { Content, Screens, Look }

    sealed record Use(string Key, string Name) { public override string ToString() => Name; }

    static LiveState Live => LiveState.Current;
    readonly List<Step> _steps = [];
    /// <summary>The screen of each display by the display's identity, as the rows show it.</summary>
    readonly Dictionary<string, string> _chosen = [];
    IReadOnlyList<Display> _shown = Array.Empty<Display>();
    int _at;
    bool _busy, _wasOpen;

    SetupDialog(XamlRoot root)
    {
        InitializeComponent();
        XamlRoot = root;
        RequestedTheme = App.Theme;
        CloseButtonText = Setup.IsWaiting ? "Skip setup" : "Cancel";
        // A library with songs keeps them, so there is nothing to ask.
        if (Setup.OffersSamples) _steps.Add(Step.Content);
        _steps.AddRange(new[] { Step.Screens, Step.Look });
        AppThemeChoice.SelectedIndex = App.Theme switch { ElementTheme.Light => 1, ElementTheme.Dark => 2, _ => 0 };
        var themes = ThemeCatalog.All.Where(t => t.Slides.Count > 0).Select(t => new SetupTheme(t)).ToList();
        Themes.ItemsSource = themes;
        Themes.SelectedItem = themes.Find(t => t.Theme == ThemeCatalog.ForNew);
        ShowDisplays();
        // A projector that someone connects now belongs in the list.
        Opened += (_, _) => { _wasOpen = true; Live.OutputChanged += ShowDisplays; };
        Closed += (_, _) => Live.OutputChanged -= ShowDisplays;
        Go(0);
    }

    public static async Task ShowAsync(XamlRoot root)
    {
        var dialog = new SetupDialog(root);
        var answer = await dialog.AskAsync();
        if (!dialog._wasOpen) return; // Another dialog was open.
        if (Setup.IsWaiting && answer != ContentDialogResult.Primary) Live.Announce("You can open the setup again in Settings › About ChurchPresenter");
        Setup.IsWaiting = false;
    }

    // ---- Steps ----
    void Go(int at)
    {
        _at = at;
        var step = _steps[at];
        StepText.Text = $"Step {at + 1} of {_steps.Count}";
        (HeadText.Text, AboutText.Text) = step switch
        {
            Step.Content => ("What do you want to start with?", "The app saves everything in a workspace on this computer. You can make more workspaces at any time."),
            Step.Screens => ("What is each display for?", "The audience sees the slides. The stage sees the words, what comes next, and a clock. These screens open when you finish."),
            _ => ("How should it look?", "You can change this at any time, for all or for one presentation."),
        };
        ContentChoice.Visibility = Ui.Vis(step == Step.Content);
        ScreensStep.Visibility = Ui.Vis(step == Step.Screens);
        LookStep.Visibility = Ui.Vis(step == Step.Look);
        Scroller.ChangeView(null, 0, null, true);
        PrimaryButtonText = at == _steps.Count - 1 ? "Finish" : "Next";
        SecondaryButtonText = at == 0 ? "" : "Back";
    }

    void OnBack(ContentDialog sender, ContentDialogButtonClickEventArgs e) { e.Cancel = true; Go(_at - 1); }

    async void OnNext(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        if (_at < _steps.Count - 1) { e.Cancel = true; Go(_at + 1); return; }
        var wait = e.GetDeferral();
        try { e.Cancel = !await ApplyAsync(); }
        finally { wait.Complete(); }
    }

    // Escape would leave the samples half way.
    void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs e) => e.Cancel = _busy;

    /// <summary>Makes the choices true. False when the samples did not get in: the dialog then says why, and nothing else changed.</summary>
    async Task<bool> ApplyAsync()
    {
        var theme = (Themes.SelectedItem as SetupTheme)?.Theme.Id;
        if (_steps[0] == Step.Content && ContentChoice.SelectedIndex == 0)
        {
            Wait(true);
            try { await AppLibrary.AddSamplesAsync(); }
            catch (Exception x) when (AppLibrary.IsDiskError(x))
            {
                (ProblemBar.Message, ProblemBar.IsOpen) = ((x.InnerException ?? x).Message, true);
                return false;
            }
            finally { Wait(false); }
        }
        Setup.Connect(_chosen);
        App.Theme = Chosen;
        // The library was read again with the samples, so the theme is another object now.
        if (theme is { } id && ThemeCatalog.All.FirstOrDefault(t => t.Id == id) is { } t) ThemeCatalog.SetForNew(t);
        return true;
    }

    void Wait(bool on)
    {
        _busy = on;
        IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = LookStep.IsHitTestVisible = !on;
        Busy.Visibility = Ui.Vis(on);
        if (on) ProblemBar.IsOpen = false;
    }

    // ---- Displays ----
    void ShowDisplays()
    {
        if (_busy || _shown.Count > 0 && _shown.SequenceEqual(Displays.All)) return;
        _shown = Displays.All;
        var here = App.Window is { } w ? Displays.Of(w.AppWindow) : null;
        var suggested = Setup.Suggest(_shown, here?.Id);
        // What the user chose for a display stays when another one comes.
        foreach (var gone in _chosen.Keys.Except(suggested.Keys).ToList()) _chosen.Remove(gone);
        foreach (var (id, screen) in suggested) _chosen.TryAdd(id, screen);
        var uses = Live.Screens.Select(s => new Use(s.Key, s.Group == ScreenGroup.Audience ? $"Audience: {s.Name}" : $"Stage: {s.Name}")).Prepend(new Use("", "Not used")).ToList();
        DisplayRows.Children.Clear();
        foreach (var d in _shown) DisplayRows.Children.Add(Row(d, d == here, uses));
        OneDisplay.IsOpen = _shown.Count < 2;
    }

    Border Row(Display d, bool here, List<Use> uses)
    {
        var styles = Application.Current.Resources;
        var box = new ComboBox { ItemsSource = uses, SelectedItem = uses.Find(u => u.Key == _chosen[d.Id]) ?? uses[0], MinWidth = 220, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, $"Use of display {d.Number}");
        AutomationProperties.SetAutomationId(box, $"SetupDisplay{d.Number}");
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is Use u) _chosen[d.Id] = u.Key; };
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = $"Display {d.Number} · {d.Name}", TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = here ? $"{d.Size} · This window is here" : d.Size, Style = (Style)styles["SecondaryCaptionTextStyle"] },
            },
        };
        var row = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new() { Width = new GridLength(80) }, new(), new() { Width = GridLength.Auto } }, Children = { OutputPicker.Map(d), text, box } };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(box, 2);
        return new Border { Style = (Style)styles["CardBorderStyle"], Padding = new Thickness(12), Child = row };
    }

    void OnIdentify(object sender, RoutedEventArgs e) =>
        OutputWindows.Identify(d => _chosen.GetValueOrDefault(d.Id) is { Length: > 0 } key ? Live.FindScreen(key)?.Name ?? "Not used" : "Not used");

    // ---- Look ----
    ElementTheme Chosen => AppThemeChoice.SelectedIndex switch { 1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default };

    /// <summary>Only the dialog shows the colors for now. The app gets them with the last button.</summary>
    void OnAppTheme(object sender, SelectionChangedEventArgs e) { if (AppThemeChoice.SelectedIndex >= 0) RequestedTheme = Chosen; }
}
