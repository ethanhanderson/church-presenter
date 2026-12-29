using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>One standard swatch.</summary>
public sealed record ColorChoice(string Name, Color Color);

/// <summary>Standard swatches and a color picker, for a flyout. Ensures: ColorChanged comes only from the user.</summary>
public sealed partial class ColorPane : UserControl
{
    static readonly ColorChoice[] Standard =
    [
        new("White", Color.FromArgb(255, 255, 255, 255)), new("Light gray", Color.FromArgb(255, 200, 200, 200)),
        new("Gray", Color.FromArgb(255, 128, 128, 128)), new("Black", Color.FromArgb(255, 0, 0, 0)),
        new("Red", Color.FromArgb(255, 229, 72, 77)), new("Orange", Color.FromArgb(255, 247, 140, 40)),
        new("Yellow", Color.FromArgb(255, 250, 204, 21)), new("Green", Color.FromArgb(255, 52, 168, 83)),
        new("Teal", Color.FromArgb(255, 43, 179, 154)), new("Blue", Color.FromArgb(255, 76, 141, 246)),
        new("Purple", Color.FromArgb(255, 147, 112, 219)), new("Transparent", Color.FromArgb(0, 0, 0, 0)),
    ];

    IReadOnlyList<ColorChoice> _choices = Standard;
    bool _syncing;

    public ColorPane()
    {
        InitializeComponent();
        Swatches.ItemsSource = _choices;
    }

    public event Action<Color>? ColorChanged;
    public IReadOnlyList<ColorChoice> Choices { get => _choices; set => Swatches.ItemsSource = _choices = value; }
    public bool IsAlphaEnabled { get => Picker.IsAlphaEnabled; set { _syncing = true; Picker.IsAlphaEnabled = value; _syncing = false; } }

    public void Show(Color color)
    {
        // The same color again would lose the hue of a black or a white.
        if (Picker.Color == color) return;
        _syncing = true;
        Picker.Color = color;
        _syncing = false;
    }

    void OnSwatches(object sender, RoutedEventArgs e)
    {
        if (Swatches.ItemsPanelRoot is ItemsWrapGrid grid) grid.MaximumRowsOrColumns = _choices.Count < 8 ? _choices.Count : 6;
    }

    void OnSwatchClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ColorChoice c) Picker.Color = c.Color; // OnPickerChanged tells it.
    }

    void OnPickerChanged(ColorPicker sender, ColorChangedEventArgs args) { if (!_syncing) ColorChanged?.Invoke(args.NewColor); }
}
