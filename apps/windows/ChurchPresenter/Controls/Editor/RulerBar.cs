using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// A ruler at the top or at the left side of a canvas, in pixels of the frame. Show draws it for a place and a zoom, and does nothing
/// when they are the same.
/// </summary>
public sealed partial class RulerBar : Canvas
{
    public const double Thick = 20;
    /// <summary>The steps between two numbers. A number needs this much room.</summary>
    static readonly double[] Steps = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000];
    const double Room = 60;

    readonly Path _ticks = new();
    readonly Rectangle _span = new() { Visibility = Visibility.Collapsed };
    readonly List<TextBlock> _numbers = [];
    (double, double, double, (double, double)?) _shown;

    public RulerBar()
    {
        Style = Resource("EditorRulerStyle");
        _ticks.Style = Resource("EditorRulerTickStyle");
        _span.Style = Resource("EditorRulerSpanStyle");
        Children.Add(_span);
        Children.Add(_ticks);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    static Style Resource(string key) => (Style)Application.Current.Resources[key];

    /// <summary>It is at the left side.</summary>
    public bool IsLeft { get; set; }

    /// <summary>The number of units between two numbers at a zoom.</summary>
    internal static double StepAt(double zoom) => Steps.FirstOrDefault(s => s * zoom >= Room, Steps[^1]);

    /// <param name="origin">Where 0 is.</param>
    /// <param name="length">The length of the ruler.</param>
    /// <param name="span">What the selection covers, in pixels of the frame.</param>
    internal void Show(double origin, double zoom, double length, (double From, double To)? span)
    {
        if (_shown == (origin, zoom, length, span)) return;
        _shown = (origin, zoom, length, span);
        double step = StepAt(zoom), part = step / 10 is var tenth && tenth * zoom >= 6 && tenth == Math.Floor(tenth) ? tenth : step / 5 is var fifth && fifth == Math.Floor(fifth) ? fifth : step / 2;
        var lines = new GeometryGroup();
        int used = 0;
        for (double n = Math.Ceiling((Thick - origin) / zoom / part); origin + n * part * zoom <= length; n++)
        {
            double at = origin + n * part * zoom;
            bool isStep = Math.Abs(n * part / step - Math.Round(n * part / step)) < 1e-6;
            double from = isStep ? 8 : 15;
            lines.Children.Add(IsLeft ? new LineGeometry { StartPoint = new(from, at), EndPoint = new(Thick, at) } : new LineGeometry { StartPoint = new(at, from), EndPoint = new(at, Thick) });
            if (!isStep) continue;
            if (used == _numbers.Count) { var add = new TextBlock { Style = Resource("EditorRulerTextStyle") }; if (IsLeft) add.RenderTransform = new RotateTransform { Angle = 90 }; _numbers.Add(add); Children.Add(add); }
            var text = _numbers[used++];
            text.Text = (n * part).ToString("0", CultureInfo.CurrentCulture);
            text.Visibility = Visibility.Visible;
            // The words of the left ruler go down from their line.
            SetLeft(text, IsLeft ? 14 : at + 3);
            SetTop(text, IsLeft ? at + 3 : 1);
        }
        for (int i = used; i < _numbers.Count; i++) _numbers[i].Visibility = Visibility.Collapsed;
        _ticks.Data = lines;
        _span.Visibility = Ui.Vis(span is not null);
        if (span is { } s)
        {
            double a = Math.Clamp(origin + s.From * zoom, Thick, Math.Max(Thick, length)), b = Math.Clamp(origin + s.To * zoom, a, Math.Max(a, length));
            (_span.Width, _span.Height) = IsLeft ? (Thick, b - a) : (b - a, Thick);
            SetLeft(_span, IsLeft ? 0 : a);
            SetTop(_span, IsLeft ? a : 0);
        }
        Clip = new RectangleGeometry { Rect = IsLeft ? new(0, 0, Thick, length) : new(0, 0, length, Thick) };
    }
}
