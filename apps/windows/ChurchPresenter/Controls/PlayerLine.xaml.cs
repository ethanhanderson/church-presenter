using System.ComponentModel;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Controls;

/// <summary>
/// One video or song of the <see cref="TransportBar"/>: play and pause, its name, the time left, its length and its position. The menu of
/// the held play button has the jumps and what happens at the end. It changes only what it shows, and never what is on air.
/// </summary>
public sealed partial class PlayerLine : UserControl
{
    readonly LiveState _live = LiveState.Current;
    TransportSource? _shown;
    /// <summary>What comes here after the drag of the slider, so that a drag never moves another source.</summary>
    (TransportSource? Source, bool Small)? _next;
    bool _scrubbing, _painting;

    public PlayerLine()
    {
        InitializeComponent();
        _ = new HoldMenu(PlayButton, () => { if (_shown is { } t) t.IsPlaying = !t.IsPlaying; }, Fill);
        // The slider handles its own pointer events, so listen with handledEventsToo to know when a drag starts and ends.
        Scrub.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => _scrubbing = true), true);
        Scrub.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        Scrub.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        Unloaded += (_, _) => { _scrubbing = false; Show(null, false); };
    }

    /// <summary>Shows this source and follows it, or nothing.</summary>
    public void Show(TransportSource? source, bool small)
    {
        if (_scrubbing && source != _shown) { _next = (source, small); return; }
        _next = null;
        if (_shown != source)
        {
            if (_shown is not null) _shown.PropertyChanged -= OnSourceProperty;
            _shown = source;
            if (source is not null) source.PropertyChanged += OnSourceProperty;
        }
        Visibility = Ui.Vis(source is not null);
        VisualStateManager.GoToState(this, small ? "Small" : "Large", false);
        Paint();
    }

    void EndScrub()
    {
        if (!_scrubbing) return;
        _scrubbing = false;
        if (_next is { } next) Show(next.Source, next.Small);
    }

    void OnSourceProperty(object? sender, PropertyChangedEventArgs e) =>
        DispatcherQueue.Post(() => { if (e.PropertyName == nameof(TransportSource.Position)) PaintTime(); else Paint(); });

    void Paint()
    {
        if (_shown is not { } t) return;
        Title.Text = t.Title;
        var ending = Ending(t);
        ToolTipService.SetToolTip(Title, $"{t.Name}: {t.Title}\n{ending}");
        GoesOn.Visibility = Ui.Vis(_live.ServiceGoesOn(t) || t.AtEnd == EndAction.Next && !_live.IsFromService(t.LayerKey));
        ToolTipService.SetToolTip(GoesOn, ending);
        AutomationProperties.SetName(GoesOn, ending);
        PlayIcon.Glyph = t.IsPlaying ? "\uE769" : "\uE768";
        var play = t.IsPlaying ? "Pause" : "Play";
        ToolTipService.SetToolTip(PlayButton, play);
        AutomationProperties.SetName(PlayButton, $"{play} {t.Title}");
        _painting = true;
        Scrub.Maximum = Math.Max(1, t.Duration);
        _painting = false;
        PaintTime();
    }

    void PaintTime()
    {
        if (_shown is not { } t) return;
        Left.Text = Time(t.Duration - t.Position);
        Length.Text = $"of {Time(t.Duration)}";
        AutomationProperties.SetName(Left, $"{Left.Text} left of {t.Title}");
        AutomationProperties.SetHelpText(Scrub, $"{Time(t.Position)} of {Time(t.Duration)}, {Left.Text} left");
        if (_scrubbing) return;
        _painting = true;
        Scrub.Value = t.Position;
        _painting = false;
    }

    string Ending(TransportSource t) => _live.ServiceGoesOn(t) ? "At the end, the next item of the service starts" : t.AtEnd switch
    {
        EndAction.Loop => "Plays again and again",
        EndAction.Next when !_live.IsFromService(t.LayerKey) => "At the end, the next one starts",
        EndAction.Stop when t.LayerKey != "audio" => "Stops and clears at the end",
        _ => t.LayerKey == "audio" ? "Stops at the end" : "Holds the last picture at the end",
    };

    static string Time(double s)
    {
        int n = (int)Math.Max(0, Math.Round(s));
        return n >= 3600 ? $"{n / 3600}:{n % 3600 / 60:00}:{n % 60:00}" : $"{n / 60}:{n % 60:00}";
    }

    void OnScrub(object sender, RangeBaseValueChangedEventArgs e) { if (!_painting && _shown is { } t) t.Position = e.NewValue; }

    void Fill(HoldMenu menu)
    {
        if (_shown is not { } t) return;
        void Jump(string glyph, string text, string id, Func<double> to) => menu.Add(glyph, text, () => t.Position = Math.Clamp(to(), 0, t.Duration), id: id);
        Jump("\uED3C", "Back 10 seconds", "TransportBack", () => t.Position - 10);
        Jump("\uED3D", "Forward 30 seconds", "TransportForward", () => t.Position + 30);
        Jump("\uE893", "Go to the last 10 seconds", "TransportEnd", () => t.Duration - 10);
        Jump("\uE892", "Start again", "TransportStart", () => 0);
        menu.Line();
        // For this cue only. The item in the bin keeps its own choice.
        bool audio = t.LayerKey == "audio";
        foreach (var (action, text, glyph) in BinMenu.EndChoices(audio))
        {
            bool now = t.AtEnd == action || audio && action == EndAction.Hold && t.AtEnd == EndAction.Stop;
            var row = menu.Add(now ? "\uE73E" : glyph, $"At the end: {text.ToLowerInvariant()}", () => { t.AtEnd = action; _live.NotifyOutput(); }, id: $"AtEnd_{action}");
            if (now) AutomationProperties.SetItemStatus(row, "Chosen");
        }
    }
}
