using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>One audio input in the bar. The live state and <see cref="InputSounds"/> have the values; this only shows them.</summary>
public sealed class AudioInputRow(AudioInput input) : Observable
{
    public AudioInput Input => input;
    /// <summary>The name when the row was made. A new name makes new rows.</summary>
    public string Name { get; } = input.Name;
    public string OnName => $"{Name} on";
    public string MuteName => $"Mute {Name}";
    public string LevelName => $"Level of {Name}";
    bool _heard, _can = true, _muted;
    double _level;
    string _trouble = "", _tip = "";
    public bool IsHeard { get => _heard; private set => Set(ref _heard, value); }
    /// <summary>False while a picture keeps it on. Mute works then.</summary>
    public bool CanTurn { get => _can; private set => Set(ref _can, value); }
    public bool IsMuted { get => _muted; private set => Set(ref _muted, value); }
    public double Level { get => _level; private set => Set(ref _level, value); }
    public string Trouble { get => _trouble; private set => Set(ref _trouble, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }

    public void Update(VideoInput? picture)
    {
        (IsHeard, CanTurn, IsMuted) = (input.IsOn || picture is not null, picture is null, input.IsMuted);
        var why = InputSounds.Trouble(input);
        Trouble = why.Length > 0 ? $"No sound: {why}" : "";
        Tip = why.Length > 0 ? Trouble : picture is not null ? $"On with the picture of {picture.Name}" : IsHeard ? "Turn off" : $"Turn on: {input.Line}";
        Measure();
    }

    public void Measure() => Level = Math.Round(IsHeard ? InputSounds.LevelOf(input) : 0);
    /// <summary>A click changes the button before the live state answers.</summary>
    public void Show() { Raise(nameof(IsHeard)); Raise(nameof(IsMuted)); }
}

/// <summary>The audio inputs on the Show page.</summary>
public sealed partial class AudioInputsBar : UserControl
{
    readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(50) };
    List<AudioInputRow> _rows = [];
    static LiveState Live => LiveState.Current;

    public AudioInputsBar()
    {
        InitializeComponent();
        _meter.Tick += (_, _) => { foreach (var r in _rows) r.Measure(); };
        Loaded += (_, _) => { Live.OutputChanged += Update; InputSounds.Changed += Update; Library.Changed += Update; Update(); };
        Unloaded += (_, _) => { Live.OutputChanged -= Update; InputSounds.Changed -= Update; Library.Changed -= Update; _meter.Stop(); };
    }

    void Update()
    {
        if (!_rows.Select(r => (r.Input, r.Name)).SequenceEqual(AudioInputs.All.Select(a => (a, a.Name))))
        {
            _rows = AudioInputs.All.Select(a => new AudioInputRow(a)).ToList();
            Rows.ItemsSource = _rows;
            Card.Visibility = Ui.Vis(_rows.Count > 0);
        }
        if (_rows.Count == 0) { _meter.Stop(); return; }
        var pictures = Live.PictureSounds();
        foreach (var r in _rows) r.Update(pictures.GetValueOrDefault(r.Input));
        if (_rows.Any(r => r.IsHeard)) _meter.Start(); else _meter.Stop();
    }

    void OnListen(object sender, RoutedEventArgs e) { if (sender is MenuFlyoutItem { Tag: AudioInputRow r }) ListenPanel.Open(Rows.TryGetElement(_rows.IndexOf(r)) as FrameworkElement ?? Card, r.Input); }
    void OnSettings(object sender, RoutedEventArgs e) { if (sender is MenuFlyoutItem { Tag: AudioInputRow r }) MainWindow.Current?.OpenSettings(typeof(Pages.AudioInputPage), r.Input); }
    void OnTurn(object sender, RoutedEventArgs e) { if (sender is ToggleButton { Tag: AudioInputRow r }) { Live.TurnInput(r.Input, !r.IsHeard); r.Show(); } }
    void OnMute(object sender, RoutedEventArgs e) { if (sender is ToggleButton { Tag: AudioInputRow r }) { Live.MuteInput(r.Input, !r.IsMuted); r.Show(); } }
}
