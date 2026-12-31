using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The colors of a gradient on a bar. A drag or the arrow keys move a color, a click on the bar adds one, and Delete takes one away while
/// more than two are there. Ensures: Changed comes only from the user, with false while a color still moves.
/// </summary>
public sealed partial class GradientBar : Grid
{
    const double Knob = 16;
    readonly Border _bar = new() { Height = 20, Margin = new(Knob / 2, 0, Knob / 2, 0), VerticalAlignment = VerticalAlignment.Center, Style = (Style)Application.Current.Resources["EditorSwatchStyle"] };
    readonly Canvas _knobs = new() { Height = 32 };
    readonly List<Thumb> _thumbs = [];
    IReadOnlyList<ColorStop> _stops = [];
    double _at;

    public GradientBar()
    {
        Height = 32;
        Children.Add(_bar);
        Children.Add(_knobs);
        // A panel without a background gets no clicks.
        _knobs.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        _knobs.Tapped += (_, e) => { if (ReferenceEquals(e.OriginalSource, _knobs)) Insert(Of(e.GetPosition(_knobs).X)); };
        SizeChanged += (_, _) => Place();
        AutomationProperties.SetName(this, "Colors of the gradient");
    }

    /// <summary>The place in the list of the color that the fields beside the bar change.</summary>
    public int Chosen { get; private set; }
    public event Action? ChosenChanged;
    public event Action<IReadOnlyList<ColorStop>, bool>? Changed;

    public void Show(IReadOnlyList<ColorStop> stops)
    {
        _stops = stops;
        if (Chosen >= stops.Count) Chosen = Math.Max(0, stops.Count - 1);
        while (_thumbs.Count > stops.Count) { _knobs.Children.Remove(_thumbs[^1]); _thumbs.RemoveAt(_thumbs.Count - 1); }
        while (_thumbs.Count < stops.Count) { _thumbs.Add(Make(_thumbs.Count)); _knobs.Children.Add(_thumbs[^1]); }
        for (int i = 0; i < stops.Count; i++)
        {
            _thumbs[i].Background = new SolidColorBrush(stops[i].Color);
            AutomationProperties.SetName(_thumbs[i], $"Color {i + 1}, {stops[i].At:P0}");
        }
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        foreach (var s in stops) brush.GradientStops.Add(new() { Color = s.Color, Offset = s.At });
        _bar.Background = brush;
        Place();
        Mark();
    }

    double Room => Math.Max(1, ActualWidth - Knob);
    double Of(double x) => Math.Clamp((x - Knob / 2) / Room, 0, 1);
    void Place() { for (int i = 0; i < _thumbs.Count; i++) Canvas.SetLeft(_thumbs[i], _stops[i].At * Room); }

    void Mark()
    {
        for (int i = 0; i < _thumbs.Count; i++)
        {
            _thumbs[i].Style = (Style)Application.Current.Resources[i == Chosen ? "EditorChosenStopStyle" : "EditorStopStyle"];
            Canvas.SetZIndex(_thumbs[i], i == Chosen ? 1 : 0);
        }
    }

    public void Choose(int at)
    {
        if (at == Chosen) return;
        Chosen = at;
        Mark();
        ChosenChanged?.Invoke();
    }

    Thumb Make(int at)
    {
        var knob = new Thumb();
        AutomationProperties.SetAutomationId(knob, $"Stop{at + 1}");
        ToolTipService.SetToolTip(knob, "Drag to move, Delete to remove");
        knob.GotFocus += (_, _) => Choose(at);
        knob.DragStarted += (_, _) => { knob.Focus(FocusState.Pointer); Choose(at); _at = _stops[at].At * Room; };
        knob.DragDelta += (_, e) => { _at += e.HorizontalChange; Move(at, Math.Clamp(_at / Room, 0, 1), false); };
        knob.DragCompleted += (_, _) => Changed?.Invoke(_stops, true);
        knob.KeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Left or VirtualKey.Right) Move(at, Math.Clamp(_stops[at].At + (e.Key == VirtualKey.Left ? -0.01 : 0.01), 0, 1), false);
            else if (e.Key == VirtualKey.Delete) Remove();
            else return;
            e.Handled = true;
        };
        return knob;
    }

    void Move(int at, double to, bool done) => Put(_stops.Select((s, i) => i == at ? s with { At = Math.Round(to, 3) } : s).ToArray(), done);
    void Put(ColorStop[] stops, bool done) { Show(stops); Changed?.Invoke(stops, done); }

    /// <summary>A new color has the one that the bar shows there.</summary>
    void Insert(double at)
    {
        at = Math.Round(at, 3);
        var sorted = _stops.OrderBy(s => s.At).ToList();
        if (sorted.Count == 0) return;
        var below = sorted.FindLast(s => s.At <= at) ?? sorted[0];
        var above = sorted.Find(s => s.At > at) ?? sorted[^1];
        double k = above.At > below.At ? Math.Clamp((at - below.At) / (above.At - below.At), 0, 1) : 0;
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * k);
        var (p, q) = (below.Color, above.Color);
        Chosen = _stops.Count;
        Put([.. _stops, new(at, Color.FromArgb(Mix(p.A, q.A), Mix(p.R, q.R), Mix(p.G, q.G), Mix(p.B, q.B)))], true);
        ChosenChanged?.Invoke();
    }

    /// <summary>Adds a color in the largest gap, for a person who does not click on the bar.</summary>
    public void Add()
    {
        var places = _stops.Select(s => s.At).Append(0).Append(1).Order().ToList();
        int widest = Enumerable.Range(0, places.Count - 1).MaxBy(i => places[i + 1] - places[i]);
        Insert((places[widest] + places[widest + 1]) / 2);
    }

    public void Remove()
    {
        if (_stops.Count <= 2) return;
        Put(_stops.Where((_, i) => i != Chosen).ToArray(), true);
        ChosenChanged?.Invoke();
    }
}
