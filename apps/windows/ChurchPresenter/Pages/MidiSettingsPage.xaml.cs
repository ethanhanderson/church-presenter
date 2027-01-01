using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>
/// Settings › MIDI. The devices show up and go by themselves, and the last message shows here, so a person can see that a device works
/// before a service. A signal that starts a macro is a trigger of that macro, and it is in this list too.
/// </summary>
public sealed partial class MidiSettingsPage : Page
{
    readonly DispatcherTimer _soon;

    public MidiSettingsPage()
    {
        InitializeComponent();
        // One change can raise more than one event.
        _soon = Ui.Pause(30, Fill);
        Loaded += (_, _) => { Midi.Changed += Soon; Midi.Heard += ShowLast; MacroEdits.Replaced += OnMacro; UndoStack.Edit.Changed += Soon; Fill(); ShowLast(); };
        Unloaded += (_, _) => { Midi.Changed -= Soon; Midi.Heard -= ShowLast; MacroEdits.Replaced -= OnMacro; UndoStack.Edit.Changed -= Soon; _soon.Stop(); };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Midi);

    void Soon() { _soon.Stop(); _soon.Start(); }
    void OnMacro(Macro m) => Soon();

    void ShowLast()
    {
        LastText.Text = Midi.Last is not { } e ? Midi.Inputs.Count == 0 ? "" : "Nothing heard yet. Press a key on the device to test it."
        : $"Last heard: {e.Text}{(Midi.LastDid.Length > 0 ? $". It did this: {Midi.LastDid}" : "")}.";
        LastText.Visibility = Ui.Has(LastText.Text);
    }

    void Fill()
    {
        _soon.Stop();
        FillDevices(InputCards, NoInputs, isInput: true, "Connect a keyboard, a pad, or a pedal. It shows up here by itself.");
        FillDevices(OutputCards, NoOutputs, isInput: false, "Connect a light desk or another MIDI device. It shows up here by itself.");
        ShowLast();
        var uses = Midi.Uses();
        NoControls.Visibility = Ui.Vis(uses.Count == 0);
        Deaf.IsOpen = uses.Count > 0 && Midi.Inputs.Count == 0;
        Deaf.Visibility = Ui.Vis(Deaf.IsOpen);
        ControlCards.Children.Clear();
        foreach (var use in uses) ControlCards.Children.Add(CardOf(use));
    }

    void FillDevices(StackPanel cards, TextBlock none, bool isInput, string connect)
    {
        var there = Midi.Devices;
        var all = (there ?? []).Where(d => d.IsInput == isInput).Concat(Midi.Missing.Where(d => d.IsInput == isInput)).ToList();
        (none.Text, none.Visibility) = (there is null ? "Looking for devices…" : connect, Ui.Vis(all.Count == 0));
        // The switches stay while only their text changes, so the focus stays on the one that the user pressed.
        if (!cards.Children.OfType<SettingsCard>().Select(c => (string)c.Tag).SequenceEqual(all.Select(d => d.Name)))
        {
            cards.Children.Clear();
            foreach (var d in all)
            {
                var name = d.Name;
                var to = new ToggleSwitch { OnContent = "On", OffContent = "Off", IsOn = Midi.IsChosen(name, isInput) };
                AutomationProperties.SetName(to, $"{(isInput ? "Listen to" : "Send to")} {name}");
                AutomationProperties.SetAutomationId(to, isInput ? "MidiInputSwitch" : "MidiOutputSwitch");
                to.Toggled += (_, _) => { if (to.IsOn != Midi.IsChosen(name, isInput)) Midi.Choose(name, isInput, to.IsOn); };
                cards.Children.Add(new SettingsCard { Header = name, Tag = name, Content = to, HeaderIcon = new FontIcon { Glyph = isInput ? "\uE765" : "\uE9E9" } });
            }
        }
        for (int i = 0; i < all.Count; i++)
        {
            var card = (SettingsCard)cards.Children[i];
            bool gone = there is not null && !there.Contains(all[i]);
            card.Description = gone ? "Not connected" : all[i].Problem.Length > 0 && Midi.IsChosen(all[i].Name, isInput) ? all[i].Problem : "";
            ((ToggleSwitch)card.Content).IsOn = Midi.IsChosen(all[i].Name, isInput);
        }
    }

    NavCard CardOf(Midi.Use use)
    {
        var remove = new Button { Style = (Style)Application.Current.Resources["IconButtonStyle"], Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 }, VerticalAlignment = VerticalAlignment.Center };
        ToolTipService.SetToolTip(remove, "Remove control");
        AutomationProperties.SetName(remove, $"Remove {use.Name}");
        AutomationProperties.SetAutomationId(remove, "RemoveMidiControl");
        remove.Click += (_, _) =>
        {
            int at = ControlCards.Children.ToList().FindIndex(c => ReferenceEquals((c as NavCard)?.Content, remove));
            Midi.Change("Remove MIDI control", use, null, null);
            // The page makes the cards anew, and the focus would go to the top of the window.
            DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                ((ControlCards.Children.ElementAtOrDefault(Math.Clamp(at, 0, Math.Max(0, ControlCards.Children.Count - 1))) as NavCard)?.Content as Control ?? AddControl).Focus(FocusState.Programmatic));
        };
        var card = new NavCard { Header = use.Name, Description = use.IsOn ? use.Signal.ToString() : $"{use.Signal}. The trigger is off in the macro.", Content = remove, IsActionIconVisible = false,
            HeaderIcon = new FontIcon { Glyph = use.Macro?.Glyph ?? GlyphOf(use.Control!.Does) } };
        AutomationProperties.SetName(card, $"{use.Name}: {use.Signal}");
        AutomationProperties.SetAutomationId(card, "MidiControlCard");
        card.Opened += async (_, _) => await MidiDialog.EditAsync(XamlRoot, use);
        return card;
    }

    static string GlyphOf(string does) => Midi.LayerOf(does)?.Glyph ?? Midi.OutputOf(does)?.Glyph ?? does switch
    {
        "SlideNext" => "\uE72A", "SlidePrevious" => "\uE72B", "ScreensAudience" => "\uE7F4", "ScreensStage" => "\uE7F8", _ => "\uE894",
    };

    async void OnAdd(object sender, RoutedEventArgs e) => await MidiDialog.EditAsync(XamlRoot, null);
}
