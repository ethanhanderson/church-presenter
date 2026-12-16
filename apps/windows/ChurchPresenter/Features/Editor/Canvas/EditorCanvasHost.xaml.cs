using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Canvas;

public sealed partial class EditorCanvasHost : UserControl
{
    public EditorCanvasHost()
    {
        InitializeComponent();
    }

    private const double MinAddObjectBarGap = 8;

    private bool _updatingViewportFloor;
    private double _artboardBottomBand = double.NaN;

    private void Viewport_ArtboardBottomBandChanged(object? sender, double band)
    {
        _artboardBottomBand = band;
        PlaceAddObjectBar();
    }

    private void AddObjectBar_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceAddObjectBar();

    // Center the bar in the free band under the slide; when the slide fills the band (zoomed in), keep it at the bottom edge.
    private void PlaceAddObjectBar()
    {
        if (double.IsNaN(_artboardBottomBand) || AddObjectBar.ActualHeight <= 0)
            return;

        double bottom = Math.Max(MinAddObjectBarGap, (_artboardBottomBand - AddObjectBar.ActualHeight) / 2);
        if (Math.Abs(AddObjectBar.Margin.Bottom - bottom) >= 0.5)
            AddObjectBar.Margin = new Thickness(0, 0, 0, Math.Round(bottom));
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateViewportFloor();

    private void FooterHost_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateViewportFloor();

    private void UpdateViewportFloor()
    {
        if (_updatingViewportFloor || HostGrid.ActualHeight <= 0)
            return;

        double remaining = Math.Max(120, HostGrid.ActualHeight - FooterHost.ActualHeight);
        bool notesOpen = DataContext is EditorWorkspaceViewModel { ShowSlideNotesDrawer: true };
        double next = notesOpen
            ? remaining
            : Math.Min(HostGrid.ActualHeight * 0.75, remaining);
        if (Math.Abs(ViewportRow.MinHeight - next) < 0.5)
            return;

        _updatingViewportFloor = true;
        try
        {
            ViewportRow.MinHeight = next;
        }
        finally
        {
            _updatingViewportFloor = false;
        }
    }
}
