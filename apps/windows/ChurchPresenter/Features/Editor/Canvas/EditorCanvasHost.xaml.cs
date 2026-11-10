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

    private bool _updatingViewportFloor;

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
