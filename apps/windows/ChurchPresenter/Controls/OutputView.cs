using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace ChurchPresenter.Controls;

/// <summary>
/// Shows what one screen, or one output of it, shows. It draws the same plans as the displays, so the operator sees what the audience
/// sees, with two differences that are for the operator: a layer that a click would clear is weaker, and a screen that is off says so.
/// A video shows its still, because a copy of each frame for a preview could make an output late.
/// </summary>
public sealed partial class OutputView : UserControl
{
    readonly LiveState _live = LiveState.Current;
    readonly PlanBuilder _builder;
    readonly Grid _root = new() { Background = new SolidColorBrush(Colors.Black) };
    readonly Grid _offPanel = new();
    readonly TextBlock _offText = new();
    PlanPanel? _moving;
    PlanImage? _still;
    bool _loaded, _waiting;

    public static readonly DependencyProperty ScreenProperty =
        DependencyProperty.Register(nameof(Screen), typeof(Screen), typeof(OutputView), new PropertyMetadata(null, (d, _) => ((OutputView)d).Render()));

    public Screen? Screen { get => (Screen?)GetValue(ScreenProperty); set => SetValue(ScreenProperty, value); }

    public static readonly DependencyProperty SnapshotProperty =
        DependencyProperty.Register(nameof(Snapshot), typeof(OutputSnapshot), typeof(OutputView), new PropertyMetadata(null, (d, _) => ((OutputView)d).Render()));

    /// <summary>
    /// A frozen output to draw instead of the live one: a macro's dry run or a moment in the history.
    /// Null draws the live output and follows it.
    /// </summary>
    public OutputSnapshot? Snapshot { get => (OutputSnapshot?)GetValue(SnapshotProperty); set => SetValue(SnapshotProperty, value); }

    /// <summary>
    /// Requires: set before it loads. True for a preview of the live screen: it moves, it fades a layer that a click would clear, and
    /// it has a fuller off state. False for a small picture that stands still.
    /// </summary>
    public bool IsMain { get; set; }

    /// <summary>One output of the screen, or null for the whole picture. It then has the part, the corners, the color and the test pattern of that display.</summary>
    public ScreenOutput? Output { get; set { field = value; Render(); } }

    public OutputView()
    {
        _builder = new(XamlFonts.Measure, _ => 0, key => IsMain && Snapshot is null && _live.IsDimmed(key));
        _offPanel.Style = (Style)Application.Current.Resources["OutputOffPanelStyle"];
        (_offText.HorizontalAlignment, _offText.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _offPanel.Children.Add(_offText);
        _root.Children.Add(_offPanel);
        Content = _root;
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) => Follow();
        SizeChanged += (_, _) => { if (Output is not null) Render(); };
    }

    /// <summary>The events can come in the other order when an element moves, so only its state now counts.</summary>
    void Follow()
    {
        if (IsLoaded == _loaded) return;
        _loaded = IsLoaded;
        if (_loaded)
        {
            _live.OutputChanged += Later; _live.Ticked += OnTick; SourceCatalog.Changed += Later; OutputWindows.Changed += Later;
            Render();
        }
        else { _live.OutputChanged -= Later; _live.Ticked -= OnTick; SourceCatalog.Changed -= Later; OutputWindows.Changed -= Later; }
    }

    /// <summary>The clock and the timers of a stage screen move with no other change.</summary>
    void OnTick() { if (Snapshot is null && Screen is { Group: ScreenGroup.Stage }) Later(); }

    /// <summary>Many changes come in one step, such as a macro. The preview draws after the last one, and after the outputs have their plans.</summary>
    void Later()
    {
        if (_waiting) return;
        _waiting = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () => { _waiting = false; Render(); });
    }

    /// <summary>The size of the picture in the place that there is.</summary>
    protected override Size MeasureOverride(Size room)
    {
        var size = PlanImage.Fit(room, _shape);
        base.MeasureOverride(size);
        return size;
    }
    double _shape = PictureSlice.Normal;

    void Render()
    {
        if (Screen is { } screen && screen.Shape != _shape) { _shape = screen.Shape; InvalidateMeasure(); }
        if (!_loaded || Screen is not { } s) return;
        if ((IsMain || Output is not null) && _moving is null) _root.Children.Insert(0, _moving = new PlanPanel { Name = "Screen" });
        if (_moving is null && _still is null) _root.Children.Insert(0, _still = new PlanImage());
        var now = Snapshot ?? _live.Snapshot();
        bool on = (now.Enabled.TryGetValue(s.Key, out var enabled) ? enabled : s.IsEnabled) || Output is not null && OutputWindows.Pattern?.Covers(s) == true;
        _offPanel.Visibility = Ui.Hide(on);
        _offText.Text = on ? "" : IsMain ? _live.OffReason(s) : !_live.IsGroupOn(s.Group) ? $"{s.Group} off" : "Off";
        _offText.Style = (Style)Application.Current.Resources[IsMain ? "OutputOffMainTextStyle" : "OutputOffTextStyle"];
        var plan = !on ? null : Output is not { } o ? ItemPicture.Whole(_builder.Build(now, s, s.Shape))
            : ActualHeight < 1 ? null : OutputWindows.PlanOf(s, o, OutputWindows.FrameOf(_builder, now, s, o, OutputWindows.ShapeOf(s, o, ActualWidth / ActualHeight)));
        _moving?.Show(plan);
        _still?.Show(plan, keep: true);
    }
}
