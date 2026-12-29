using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>Shows the zoom of a canvas and changes it. Requires: EditorCanvas.Connect gives it the canvas.</summary>
public sealed partial class ZoomButton : DropDownButton
{
    public EditorCanvas? Canvas
    {
        get;
        set
        {
            if (field is not null) field.ZoomChanged -= Show;
            field = value;
            if (field is not null) field.ZoomChanged += Show;
            Show();
        }
    }

    public ZoomButton()
    {
        InitializeComponent();
        void On(MenuFlyoutItem item, Action<EditorCanvas> act) => item.Click += (_, _) => { if (Canvas is { } c) { act(c); c.Focus(FocusState.Programmatic); } };
        On(ZoomIn, c => c.ZoomIn());
        On(ZoomOut, c => c.ZoomOut());
        On(FitAll, c => c.Fit());
        On(FitPicked, c => c.FitSelection());
        On(Half, c => c.ZoomTo(0.5));
        On(Full, c => c.ZoomTo(1));
        On(Double, c => c.ZoomTo(2));
        On(Large, c => c.ZoomTo(4));
        Menu.Opening += (_, _) => FitPicked.IsEnabled = Canvas?.Selection.All.Count > 0;
    }

    void Show() => Content = $"{(Canvas?.Zoom ?? 1) * 100:0}%";
}
