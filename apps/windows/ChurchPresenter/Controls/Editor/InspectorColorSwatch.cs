using System.ComponentModel;
using System.Runtime.CompilerServices;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// One gradient stop in the Editor color flyout (ramp handle and stop list).
/// </summary>
public sealed class InspectorColorSwatch : INotifyPropertyChanged
{
    private string _hex;
    private Color _color;
    private SolidColorBrush _fill;
    private double _position;
    private double _opacity;
    private bool _canRemove;
    private bool _isSelected;

    public InspectorColorSwatch(
        int index,
        string hex,
        Color color,
        double position = 0,
        double opacity = 1,
        bool canRemove = false,
        bool isSelected = false)
    {
        Index = index;
        _hex = hex;
        _color = color;
        _fill = new SolidColorBrush(color);
        _position = position;
        _opacity = Math.Clamp(opacity, 0d, 1d);
        _canRemove = canRemove;
        _isSelected = isSelected;
    }

    public InspectorColorSwatch(string hex, Color color)
        : this(0, hex, color)
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Index { get; set; }

    public string Hex
    {
        get => _hex;
        set
        {
            if (string.Equals(_hex, value, StringComparison.OrdinalIgnoreCase))
                return;

            _hex = value;
            Notify(nameof(Hex));
        }
    }

    public Color Color
    {
        get => _color;
        set => UpdatePaint(value);
    }

    public SolidColorBrush Fill => _fill;

    public double Position
    {
        get => _position;
        set
        {
            double next = Math.Clamp(value, 0d, 100d);
            if (Math.Abs(_position - next) < 1e-6)
                return;

            _position = next;
            Notify(nameof(Position));
            Notify(nameof(PositionLabel));
        }
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            double next = Math.Clamp(value, 0d, 1d);
            if (Math.Abs(_opacity - next) < 1e-6)
                return;

            _opacity = next;
            Notify(nameof(Opacity));
            Notify(nameof(OpacityPercent));
            Notify(nameof(OpacityLabel));
        }
    }

    public bool CanRemove
    {
        get => _canRemove;
        set
        {
            if (_canRemove == value)
                return;

            _canRemove = value;
            Notify(nameof(CanRemove));
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
                return;

            _isSelected = value;
            Notify(nameof(IsSelected));
            Notify(nameof(RowBackground));
        }
    }

    public Brush RowBackground
    {
        get
        {
            if (!_isSelected)
                return new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

            if (Application.Current.Resources.TryGetValue("SubtleFillColorSecondaryBrush", out object? subtle)
                && subtle is Brush subtleBrush)
            {
                return subtleBrush;
            }

            return new SolidColorBrush(Color.FromArgb(0x0F, 0x00, 0x00, 0x00));
        }
    }

    public string PositionLabel => $"{Math.Clamp((int)Math.Round(_position), 0, 100)}%";

    public int OpacityPercent => Math.Clamp((int)Math.Round(_opacity * 100d), 0, 100);

    public string OpacityLabel => OpacityPercent.ToString();

    public void PreviewPaint(Color color)
    {
        _color = color;
        _hex = $"{color.R:X2}{color.G:X2}{color.B:X2}";
        _opacity = Math.Clamp(color.A / 255d, 0d, 1d);
        _fill.Color = Color.FromArgb(color.A, color.R, color.G, color.B);
    }

    public void UpdatePaint(Color color)
    {
        _color = color;
        _hex = $"{color.R:X2}{color.G:X2}{color.B:X2}";
        _opacity = Math.Clamp(color.A / 255d, 0d, 1d);
        _fill.Color = Color.FromArgb(color.A, color.R, color.G, color.B);
        Notify(nameof(Color));
        Notify(nameof(Hex));
        Notify(nameof(Fill));
        Notify(nameof(Opacity));
        Notify(nameof(OpacityPercent));
        Notify(nameof(OpacityLabel));
    }

    public void UpdateFromDocument(string hex, Color color, double position, double opacity, bool canRemove, bool isSelected)
    {
        Hex = hex;
        Position = position;
        Opacity = opacity;
        CanRemove = canRemove;
        IsSelected = isSelected;
        _color = Color.FromArgb((byte)Math.Clamp(Math.Round(opacity * 255d), 0, 255), color.R, color.G, color.B);
        _fill = new SolidColorBrush(_color);
        Notify(nameof(Color));
        Notify(nameof(Fill));
    }

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
