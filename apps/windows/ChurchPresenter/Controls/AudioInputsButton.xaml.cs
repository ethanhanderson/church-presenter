using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The audio inputs on the Show page. A click mutes the inputs that are on, or ends that. While none is on, it opens the list, because
/// only the operator can say which one to turn on. A library without inputs shows nothing.
/// </summary>
public sealed partial class AudioInputsButton : UserControl
{
    static LiveState Live => LiveState.Current;
    bool _shows;

    public AudioInputsButton()
    {
        InitializeComponent();
        Loaded += (_, _) => { Live.OutputChanged += Update; InputSounds.Changed += Update; Library.Changed += Update; Update(); };
        Unloaded += (_, _) => { Live.OutputChanged -= Update; InputSounds.Changed -= Update; Library.Changed -= Update; };
    }

    void Update()
    {
        Visibility = Ui.Vis(AudioInputs.All.Count > 0);
        var heard = Live.HeardInputs();
        bool live = heard.Any(a => !a.IsMuted);
        // The button changes its own state at a click, before the live state answers.
        _shows = true;
        Split.IsChecked = live;
        _shows = false;
        VisualStateManager.GoToState(this, heard.Count > 0 && !live ? "Muted" : "NotMuted", false);
        var trouble = heard.Select(a => (a.Name, Why: InputSounds.Trouble(a))).FirstOrDefault(t => t.Why.Length > 0);
        Mark.Visibility = Ui.Vis(trouble.Why is not null);
        string names = heard.Count == 1 ? heard[0].Name : $"{heard.Count} audio inputs";
        ToolTipService.SetToolTip(Split, trouble.Why is not null ? $"No sound from {trouble.Name}: {trouble.Why}" : heard.Count == 0 ? "Audio inputs" : live ? $"Mute {names}" : $"Unmute {names}");
        AutomationProperties.SetName(Split, heard.Count == 0 ? "Audio inputs, all off" : $"Audio inputs, {names} {(live ? "on" : "muted")}");
    }

    void OnClick(ToggleSplitButton sender, ToggleSplitButtonIsCheckedChangedEventArgs e)
    {
        if (_shows) return;
        var heard = Live.HeardInputs();
        if (heard.Count > 0) Live.MuteHeardInputs(heard.Any(a => !a.IsMuted)); else List.ShowAt(Split);
        Update();
    }
}
