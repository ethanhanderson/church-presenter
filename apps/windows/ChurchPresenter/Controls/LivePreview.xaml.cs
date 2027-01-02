using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls;

/// <summary>
/// The large picture of the Show page: what one screen shows now. An operator looks at the first audience screen nearly all the time, so the
/// choice of another one is in the menu of the picture, and the picture has the name of its screen only while it is another one. It also
/// says when the audio inputs are muted. A screen whose display is gone is an alert in the title bar.
/// </summary>
public sealed partial class LivePreview : UserControl
{
    readonly LiveState _live = LiveState.Current;
    static Window? _popOut;

    public LivePreview()
    {
        InitializeComponent();
        _ = new HoldMenu(Frame, null, Fill) { AtPointer = true };
        Loaded += (_, _) => { _live.OutputChanged += Update; Update(); };
        Unloaded += (_, _) => _live.OutputChanged -= Update;
    }

    void Update()
    {
        var screen = _live.PreviewScreen;
        View.Screen = screen;
        OtherScreenText.Text = screen.Name;
        OtherScreen.Visibility = Ui.Vis(screen != _live.ScreensIn(ScreenGroup.Audience).FirstOrDefault());
        var heard = _live.HeardInputs();
        bool muted = heard.Count > 0 && heard.All(a => a.IsMuted);
        MutedText.Text = heard.Count == 1 ? $"{heard[0].Name} muted" : "Audio inputs muted";
        Muted.Visibility = Ui.Vis(muted);
        AutomationProperties.SetName(Frame, $"Preview of {screen.Name}{(_live.OffReason(screen) is { } off ? $", {off}" : "")}{(muted ? $", {MutedText.Text}" : "")}");
    }

    void Fill(HoldMenu menu)
    {
        foreach (var s in _live.Screens)
        {
            var state = _live.OffReason(s) is not null ? "Off" : s.MissingDisplays.Length > 0 ? $"{s.MissingDisplays} is not connected" : "";
            var row = menu.Add(s == _live.PreviewScreen ? "\uE73E" : s.Glyph, s.Name, () => _live.PreviewScreen = s, state, id: $"Preview_{s.Key}");
            if (s == _live.PreviewScreen) AutomationProperties.SetItemStatus(row, "Chosen");
        }
        menu.Line();
        menu.Add("\uE8A7", "Pop out the preview", PopOut, id: "PopOut");
        menu.Add("\uE713", "Screen settings…", () => MainWindow.Current?.OpenSettings(typeof(ScreensSettingsPage)), id: "ScreenSettings");
    }

    /// <summary>The preview in a small window that stays on top. It shows the screen that is chosen in the preview, with its sound.</summary>
    void PopOut()
    {
        // One is enough: the next click brings it to the front.
        if (_popOut is { } open) { open.Activate(); return; }
        var w = _popOut = new Window { Title = "Program preview", ExtendsContentIntoTitleBar = true };
        w.Closed += (_, _) => _popOut = null;
        var view = new OutputView { Screen = _live.PreviewScreen, IsMain = true };
        void Follow() { if (view.Screen != _live.PreviewScreen) view.Screen = _live.PreviewScreen; }
        _live.OutputChanged += Follow;
        w.Closed += (_, _) => _live.OutputChanged -= Follow;
        // The meters are under the close button of the window.
        w.Content = new Grid { Background = new SolidColorBrush(Colors.Black), Children = { view, new RoomMeter { Margin = new(8, 36, 8, 8), HorizontalAlignment = HorizontalAlignment.Right } } };
        w.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.CompactOverlay);
        w.AppWindow.Resize(new Windows.Graphics.SizeInt32(640, 360));
        // The close button is on the picture too. Without a plate nobody sees it on a white slide.
        var bar = w.AppWindow.TitleBar;
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = ColorHelper.FromArgb(0xA6, 0, 0, 0);
        bar.ButtonForegroundColor = bar.ButtonInactiveForegroundColor = Colors.White;
        w.Activate();
    }
}
