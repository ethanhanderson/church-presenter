using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The live outline and the selection overlay, as the slide cards draw them, for media, audio, prop, playlist,
/// message, timer and macro items. Place it last in the item's root grid so it covers the item.
/// </summary>
public sealed partial class CueOverlay : UserControl
{
    public CueOverlay()
    {
        InitializeComponent();
        Loaded += (_, _) => Paint();
    }

    public static readonly DependencyProperty IsLiveProperty =
        DependencyProperty.Register(nameof(IsLive), typeof(bool), typeof(CueOverlay), new PropertyMetadata(false, (d, _) => ((CueOverlay)d).Paint()));
    public static readonly DependencyProperty IsSelectedProperty =
        DependencyProperty.Register(nameof(IsSelected), typeof(bool), typeof(CueOverlay), new PropertyMetadata(false, (d, _) => ((CueOverlay)d).Paint()));
    public static readonly DependencyProperty ShowCheckProperty =
        DependencyProperty.Register(nameof(ShowCheck), typeof(bool), typeof(CueOverlay), new PropertyMetadata(true, (d, _) => ((CueOverlay)d).Paint()));
    public static readonly DependencyProperty RadiusProperty =
        DependencyProperty.Register(nameof(Radius), typeof(double), typeof(CueOverlay), new PropertyMetadata(8.0, (d, _) => ((CueOverlay)d).Paint()));

    /// <summary>On air now. Follows the engine, not the pointer.</summary>
    public bool IsLive { get => (bool)GetValue(IsLiveProperty); set => SetValue(IsLiveProperty, value); }
    public bool IsSelected { get => (bool)GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    /// <summary>Cards show a check; list rows are too short for one.</summary>
    public bool ShowCheck { get => (bool)GetValue(ShowCheckProperty); set => SetValue(ShowCheckProperty, value); }
    /// <summary>The item's corner radius: 8 for cards, 4 for list rows.</summary>
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    void Paint()
    {
        if (LiveRing is null) return;
        var r = new CornerRadius(Radius);
        LiveRing.CornerRadius = Tint.CornerRadius = OuterRing.CornerRadius = r;
        InnerRing.CornerRadius = new CornerRadius(Math.Max(0, Radius - 3));
        LiveRing.Visibility = Ui.Vis(IsLive);
        SelectedLayer.Visibility = Ui.Vis(IsSelected);
        Check.Visibility = Ui.Vis(ShowCheck);
    }
}
