using ChurchPresenter.Data;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>Sets the place and the blend of a layer. Each change goes to the screens at once.</summary>
public sealed partial class LayerPlace : UserControl
{
    static readonly (string Name, LayerArea? Area)[] Known =
    [
        ("Whole screen", null), ("Left half", new(0, 0, 0.5, 1)), ("Right half", new(0.5, 0, 0.5, 1)), ("Upper two thirds", new(0, 0, 1, 0.6667)), ("Lower third", new(0, 0.6667, 1, 0.3333)),
        ("Top left corner", new(0.03, 0.05, 0.3, 0.3)), ("Top right corner", new(0.67, 0.05, 0.3, 0.3)), ("Bottom left corner", new(0.03, 0.65, 0.3, 0.3)), ("Bottom right corner", new(0.67, 0.65, 0.3, 0.3)),
    ];
    static readonly PictureBlend[] Modes = Enum.GetValues<PictureBlend>();

    bool _filling;

    public LayerPlace()
    {
        InitializeComponent();
        Places.ItemsSource = Known.Select(k => k.Name).Append("Own place").ToArray();
        Blends.ItemsSource = Modes.Select(Data.Layer.BlendName).ToArray();
        Places.SelectionChanged += (_, _) => { if (!_filling && Places.SelectedIndex is >= 0 and var i && i < Known.Length) Put(Known[i].Area); };
        Blends.SelectionChanged += (_, _) => { if (!_filling && Blends.SelectedIndex >= 0) Put(Layer?.Area); };
        foreach (var box in new[] { PlaceX, PlaceY, PlaceW, PlaceH }) box.ValueChanged += (_, _) => { if (!_filling) Put(LayerArea.Of(Part(PlaceX), Part(PlaceY), Part(PlaceW), Part(PlaceH))); };
        Fills.Toggled += (_, _) => { if (!_filling && Layer is { } l) { l.Fills = Fills.IsOn; LiveState.Current.NotifyOutput(); } };
        Loaded += (_, _) => Fill();
    }

    public Layer? Layer { get; set { field = value; Fill(); } }

    static double Part(NumberBox box) => double.IsNaN(box.Value) ? 0 : box.Value / 100;

    void Put(LayerArea? area)
    {
        if (Layer is not { } l) return;
        LiveState.Current.SetPlace(l.Key, area, Modes[Math.Max(0, Blends.SelectedIndex)]);
        Fill(); // A value that does not fit on the screen changed.
    }

    void Fill()
    {
        if (Layer is not { } l) return;
        _filling = true;
        Title.Text = l.Name;
        int at = Array.FindIndex(Known, k => k.Area == l.Area);
        Places.SelectedIndex = at >= 0 ? at : Known.Length;
        var a = l.Area ?? new();
        (PlaceX.Value, PlaceY.Value, PlaceW.Value, PlaceH.Value) = (Math.Round(a.X * 100, 2), Math.Round(a.Y * 100, 2), Math.Round(a.Width * 100, 2), Math.Round(a.Height * 100, 2));
        Blends.SelectedIndex = Array.IndexOf(Modes, l.Blend);
        (Fills.Visibility, Fills.IsOn) = (Ui.Vis(l.IsVideo), l.Fills);
        _filling = false;
    }
}
