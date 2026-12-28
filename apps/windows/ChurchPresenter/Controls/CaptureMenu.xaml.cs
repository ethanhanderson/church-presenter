using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>One recording or stream in the menu. The live state has the values; this only shows them.</summary>
public sealed class CaptureRow(CapturePreset preset) : Observable
{
    public CapturePreset Preset => preset;
    /// <summary>The name when the row was made. A new name makes new rows.</summary>
    public string Name { get; } = preset.Name;
    string _line = "", _act = "";
    bool _can;
    public string Line { get => _line; private set => Set(ref _line, value); }
    public string Act { get => _act; private set { if (Set(ref _act, value)) Raise(nameof(ActName)); } }
    public bool CanAct { get => _can; private set => Set(ref _can, value); }
    public string ActName => $"{Act} {Name}";

    public void Update(CaptureRun? run, string missing)
    {
        Line = run?.Line ?? (missing.Length > 0 ? $"It {missing}" : preset.Summary);
        Act = run is { IsRunning: true } ? "Stop" : "Start";
        CanAct = run is { IsRunning: true } ? run.State != CaptureState.Stopping : missing.Length == 0;
    }
}

/// <summary>
/// Recording and streaming in the title bar, so the operator sees on every page that one runs, for how long, and that it has a problem.
/// ProPresenter has one capture in a pop-over with all of its settings; here the settings have a page, and the menu only starts and stops.
/// </summary>
public sealed partial class CaptureMenu : UserControl
{
    static LiveState Live => LiveState.Current;
    List<CaptureRow> _rows = [];
    /// <summary>Opens the settings of the recordings and streams.</summary>
    public event Action? Edits;

    public CaptureMenu()
    {
        InitializeComponent();
        Loaded += (_, _) => { Live.CapturesChanged += Show; Library.Changed += Show; Show(); };
        Unloaded += (_, _) => { Live.CapturesChanged -= Show; Library.Changed -= Show; };
    }

    void Show()
    {
        var runs = Live.CaptureRuns.Where(r => r.IsRunning).ToList();
        bool bad = Live.CaptureRuns.Any(r => r.Trouble.Length > 0);
        Dot.Visibility = Ui.Vis(runs.Count > 0 || bad);
        Icon.Visibility = Ui.Vis(runs.Count == 0 && !bad);
        Dot.Style = (Style)Application.Current.Resources[bad ? "SignalSomeStyle" : "SignalRecordStyle"];
        // A stream is what others see, so it has the text when both run.
        var first = runs.Find(r => r.Settings.IsStream) ?? runs.FirstOrDefault();
        Text.Text = first is null ? "Record" : first.State switch { CaptureState.Starting => "Starts…", CaptureState.Stopping => "Finishes…", _ => $"{(first.Settings.IsStream ? "Live" : "Rec")} {first.Time}" };
        var all = string.Join("\n", Live.CaptureRuns.Select(r => $"{r.Preset.Name}: {r.Line}"));
        ToolTipService.SetToolTip(Button, all.Length > 0 ? all : "Record or stream");
        AutomationProperties.SetName(Button, all.Length > 0 ? all : "Record or stream");
        if (Menu.IsOpen) Fill();
    }

    void OnOpening(object? sender, object e) => Fill();

    void Fill()
    {
        // One whose item is gone still runs, and needs its Stop.
        var shown = Captures.All.Concat(Live.CaptureRuns.Select(r => r.Preset)).DistinctBy(p => p.Id).ToList();
        if (!_rows.Select(r => (r.Preset, r.Name)).SequenceEqual(shown.Select(p => (p, p.Name)))) Rows.ItemsSource = _rows = shown.Select(p => new CaptureRow(p)).ToList();
        foreach (var r in _rows) r.Update(Live.RunOf(r.Preset), r.Preset.Missing());
        None.Visibility = Ui.Vis(_rows.Count == 0);
        Edit.Content = _rows.Count == 0 ? "Set up…" : "Edit recordings and streams…";
    }

    void OnAct(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CaptureRow r }) return;
        if (Live.IsCapturing(r.Preset)) Live.StopCapture(r.Preset); else Live.StartCapture(r.Preset);
    }

    void OnEdit(object sender, RoutedEventArgs e) { Menu.Hide(); Edits?.Invoke(); }
}
