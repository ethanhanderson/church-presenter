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
/// One transport for every timed source on the output layers. It shows the source cued last; a tab shows another until
/// the next cue. Nothing on it changes what is on air except play, pause and position of the source it shows.
/// </summary>
public sealed partial class TransportBar : UserControl
{
    readonly LiveState _live = LiveState.Current;
    TransportSource? _shown;
    int _seenCue = -1;
    bool _scrubbing, _painting, _cueWhileScrubbing;
    string _tabsKey = "";
    /// <summary>Seconds before the end that the end button jumps to. Right-click the button to change it, as in ProPresenter.</summary>
    int _endOffset = 10;
    static readonly int[] EndOffsets = [0, 10, 30, 60, 90];

    public TransportBar()
    {
        InitializeComponent();
        // The slider handles its own pointer events, so listen with handledEventsToo to know when a drag starts and ends.
        Scrub.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => _scrubbing = true), true);
        Scrub.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        Scrub.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        Loaded += (_, _) => { _live.OutputChanged += Update; _live.PropertyChanged += OnLiveProperty; Update(); };
        Unloaded += (_, _) => { _live.OutputChanged -= Update; _live.PropertyChanged -= OnLiveProperty; Watch(null); };
    }

    void OnLiveProperty(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(LiveState.Continuous)) PaintAttributes(_shown); }

    /// <summary>Timed sources whose layer is on. An image or a live input has no time to drive, so it gets no tab.</summary>
    List<TransportSource> Active() => _live.Transport.Where(t => t.Duration > 0 && _live.Layers.Any(l => l.Key == t.LayerKey && l.IsOn)).ToList();

    void Update()
    {
        var active = Active();
        // A new cue brings its source forward. During a drag the switch waits, so the drag never scrubs the new source.
        if (_live.CueCount != _seenCue)
        {
            if (_scrubbing) _cueWhileScrubbing = true;
            else
            {
                _seenCue = _live.CueCount;
                if (active.FirstOrDefault(a => a.LayerKey == _live.LastCued) is { } cued) _shown = cued;
            }
        }
        // The shown source went off air: fall back to the one cued most recently, not to a fixed layer.
        if (_shown is null || !active.Contains(_shown)) _shown = active.OrderByDescending(a => a.CueOrder).FirstOrDefault();
        BuildTabs(active);
        Watch(_shown);
        PaintSource();
    }

    void EndScrub()
    {
        if (!_scrubbing) return;
        _scrubbing = false;
        if (_cueWhileScrubbing) { _cueWhileScrubbing = false; Update(); }
    }

    /// <summary>
    /// Icon tabs in stack order, like the clear buttons, at the transport buttons' 16 px icon size. A repeated icon
    /// carries the clear panel's number; the tooltip names the layer and its file. One source needs no tabs.
    /// </summary>
    void BuildTabs(List<TransportSource> active)
    {
        var ordered = active.OrderBy(a => _live.Layers.IndexOf(_live.Layers.First(l => l.Key == a.LayerKey))).ToList();
        var key = string.Join(",", ordered.Select(a => a.LayerKey + "|" + a.Name)) + ">" + _shown?.LayerKey;
        if (key == _tabsKey) return;
        _tabsKey = key;
        _painting = true;
        Sources.Items.Clear();
        foreach (var a in ordered)
        {
            var twins = _live.Layers.Where(l => l.Glyph == a.Glyph).ToList();
            var number = twins.Count > 1 ? (twins.FindIndex(l => l.Key == a.LayerKey) + 1).ToString() : null;
            var item = new SelectorBarItem
            {
                Tag = a, Icon = new FontIcon { Glyph = a.Glyph, FontSize = 16 }, Text = number, IsSelected = a == _shown,
                Padding = new Thickness(7, 6, 7, 4), // As wide as the playback buttons and 32 DIP high: icon 16, pill under it.
            };
            ToolTipService.SetToolTip(item, $"{a.Name}: {a.Title}");
            AutomationProperties.SetName(item, $"{a.Name}: {a.Title}");
            AutomationProperties.SetAutomationId(item, $"Tx_{a.LayerKey}");
            Sources.Items.Add(item);
        }
        _painting = false;
        Sources.Visibility = ordered.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        RoleMark.Visibility = ordered.Count > 1 ? Visibility.Collapsed : Visibility.Visible;
    }

    void OnSourceChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_painting || sender.SelectedItem?.Tag is not TransportSource t || t == _shown) return;
        _shown = t;
        _tabsKey = "";
        Watch(t);
        PaintSource();
    }

    // ---- The shown source ----
    TransportSource? _watched;

    /// <summary>The engine tick moves Position; follow the shown source's own changes rather than polling.</summary>
    void Watch(TransportSource? t)
    {
        if (_watched == t) return;
        if (_watched is not null) _watched.PropertyChanged -= OnSourceProperty;
        _watched = t;
        if (t is not null) t.PropertyChanged += OnSourceProperty;
    }

    void OnSourceProperty(object? sender, PropertyChangedEventArgs e) =>
        DispatcherQueue.TryEnqueue(() => { if (e.PropertyName == nameof(TransportSource.Position)) PaintTime(); else PaintSource(); });

    void PaintSource()
    {
        var t = _shown;
        bool on = t is not null;
        foreach (var c in new Control[] { BackButton, PlayButton, ForwardButton, Scrub, EndButton }) c.IsEnabled = on;
        Title.Text = t?.Title ?? "";
        VisualStateManager.GoToState(this, on ? "Playing" : "Idle", false);
        PaintAttributes(t);
        // The idle bar shows no words; screen readers still hear its state.
        AutomationProperties.SetName(this, t is null ? "Transport, no media playing" : $"Transport, {t.Name}: {t.Title}");
        ToolTipService.SetToolTip(Title, t?.Title);
        PlayIcon.Glyph = t?.IsPlaying == true ? "" : "";
        var playName = t?.IsPlaying == true ? "Pause" : "Play";
        ToolTipService.SetToolTip(PlayButton, playName);
        AutomationProperties.SetName(PlayButton, playName);
        var endName = _endOffset == 0 ? "Go to the end" : $"Go to the last {_endOffset} seconds";
        ToolTipService.SetToolTip(EndButton, endName + " (right-click to change)");
        AutomationProperties.SetName(EndButton, endName);
        _painting = true;
        Scrub.Maximum = Math.Max(1, t?.Duration ?? 1);
        _painting = false;
        PaintTime();
    }

    void PaintTime()
    {
        var t = _shown;
        Elapsed.Text = t is null ? "" : Fmt(t.Position);
        Length.Text = t is null ? "" : Fmt(t.Duration);
        var left = t is null ? "" : $"{Fmt(t.Duration - t.Position)} left";
        ToolTipService.SetToolTip(Length, left);
        AutomationProperties.SetHelpText(Scrub, t is null ? "" : $"{Fmt(t.Position)} of {Fmt(t.Duration)}, {left}");
        if (_scrubbing) return;
        _painting = true;
        Scrub.Value = t?.Position ?? 0;
        _painting = false;
        if (t is not null && (PlayIcon.Glyph == "") != t.IsPlaying) PaintSource();
    }

    /// <summary>
    /// Role: background media plays under the slides, foreground media over them, audio has no picture.
    /// Ending: what this cue does when it is over.
    /// </summary>
    void PaintAttributes(TransportSource? t)
    {
        var kind = t is null ? (LayerKind?)null : _live.Layers.FirstOrDefault(l => l.Key == t.LayerKey)?.Kind;
        var (glyph, role) = kind switch
        {
            LayerKind.Audio => ("\uE767", "Audio: no picture"),
            LayerKind.Media => ("\uE81E", "Background: plays under the slides"),
            null => ("", ""),
            _ => ("\uE7C4", "Foreground: plays over the slides"),
        };
        RoleMark.Glyph = glyph;
        ToolTipService.SetToolTip(RoleMark, role);
        AutomationProperties.SetName(RoleMark, role);
        var (mark, ending) = t is not null && _live.ServiceGoesOn(t) ? ("\uE893", "At the end: the next item of the service starts") : t?.AtEnd switch
        {
            EndAction.Loop => ("\uE8EE", "Loops"),
            EndAction.Next when !_live.IsFromService(t.LayerKey) => ("\uE893", "At the end: goes to the next one"),
            EndAction.Stop when kind != LayerKind.Audio => ("\uE71A", "At the end: stops and clears the layer"),
            _ => ("\uE8ED", kind == LayerKind.Audio ? "Plays once, then stops" : "Plays once, then holds the last picture"),
        };
        LoopMark.Glyph = t is null ? "" : mark;
        ToolTipService.SetToolTip(LoopMark, ending);
        AutomationProperties.SetName(LoopMark, ending);
    }

    static string Fmt(double s)
    {
        s = Math.Max(0, Math.Round(s));
        return s >= 3600 ? $"{(int)s / 3600}:{(int)s % 3600 / 60:00}:{(int)s % 60:00}" : $"{(int)s / 60}:{(int)s % 60:00}";
    }

    // ---- Commands ----
    void OnScrub(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_painting || _shown is null) return;
        _shown.Position = e.NewValue;
    }

    void OnPlay(object sender, RoutedEventArgs e) { if (_shown is null) return; _shown.IsPlaying = !_shown.IsPlaying; PaintSource(); }
    void OnBack(object sender, RoutedEventArgs e) => Seek(-10);
    void OnForward(object sender, RoutedEventArgs e) => Seek(30);
    void OnEnd(object sender, RoutedEventArgs e) { if (_shown is { } t) t.Position = Math.Max(0, t.Duration - _endOffset); }

    void Seek(double by)
    {
        if (_shown is not { } t) return;
        t.Position = Math.Clamp(t.Position + by, 0, t.Duration);
    }

    void OnEndMenuOpening(object? sender, object e)
    {
        EndMenu.Items.Clear();
        foreach (var s in EndOffsets)
        {
            var item = new RadioMenuFlyoutItem { Text = s == 0 ? "Go to the end" : $"Go to the last {s} seconds", GroupName = "end", IsChecked = s == _endOffset };
            item.Click += (_, _) => { _endOffset = s; PaintSource(); };
            EndMenu.Items.Add(item);
        }
        EndMenu.Items.Add(new MenuFlyoutSeparator());
        // For this cue only. The item in the bin keeps its own choice.
        bool audio = _shown?.LayerKey == "audio";
        foreach (var (action, text, _) in BinMenu.EndChoices(audio))
        {
            var item = new RadioMenuFlyoutItem { Text = "At the end: " + text.ToLowerInvariant(), GroupName = "atEnd", IsEnabled = _shown is not null, IsChecked = _shown is { } now && (now.AtEnd == action || audio && action == EndAction.Hold && now.AtEnd == EndAction.Stop) };
            item.Click += (_, _) => { if (_shown is { } t) { t.AtEnd = action; PaintSource(); } };
            EndMenu.Items.Add(item);
        }
    }
}
