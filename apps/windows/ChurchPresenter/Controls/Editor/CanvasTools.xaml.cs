using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The tools of an editor canvas that are not about one object. It looks for problems when the picture stays the same for a moment.
/// Requires: EditorCanvas.Connect gives it the canvas.
/// </summary>
public sealed partial class CanvasTools : UserControl
{
    readonly DispatcherTimer _pause;
    EditorCanvas? _canvas;
    VersionBar? _versions;
    /// <summary>The number of the last check. A slow answer to an older one does not count.</summary>
    int _check;

    public CanvasTools()
    {
        InitializeComponent();
        _pause = Ui.Pause(600, Check);
        void On(MenuFlyoutItem item, Action<EditorCanvas> act) => item.Click += (_, _) => { if (_canvas is { } c) { act(c); c.Focus(FocusState.Programmatic); } };
        On(SafeAreaToggle, c => c.ShowSafeArea = SafeAreaToggle.IsChecked);
        On(RulersToggle, _ => CanvasGuides.IsOn = RulersToggle.IsChecked);
        On(Upright, c => Add(c, true));
        On(Level, c => Add(c, false));
        On(NoGuides, c => c.ClearGuides());
        Menu.Opening += (_, _) => (SafeAreaToggle.IsChecked, RulersToggle.IsChecked, NoGuides.IsEnabled) = (_canvas?.ShowSafeArea == true, CanvasGuides.IsOn, CanvasGuides.IsOn && CanvasGuides.All.Count > 0);
        Loaded += (_, _) => Later();
        Unloaded += (_, _) => { _pause.Stop(); _check++; };
    }

    /// <summary>False for a canvas whose words nobody reads, such as a mask.</summary>
    public bool ShowsProblems { get; set; } = true;
    /// <summary>False when all of the display shows, as on a stage screen.</summary>
    public bool HasSafeArea { get; set; } = true;
    /// <summary>False when what is behind the objects is only an example, as for a prop.</summary>
    public bool KnowsBehind { get; set; } = true;

    /// <summary>The tools are in a bar over the canvas, so their menu opens downward.</summary>
    public bool IsOnTop { get => Menu.Placement == FlyoutPlacementMode.BottomEdgeAlignedLeft; set => Menu.Placement = value ? FlyoutPlacementMode.BottomEdgeAlignedLeft : FlyoutPlacementMode.TopEdgeAlignedLeft; }

    internal void Connect(EditorCanvas canvas, VersionBar? versions)
    {
        (_canvas, _versions) = (canvas, versions);
        canvas.PictureChanged += Later;
    }

    static void Add(EditorCanvas canvas, bool upright) { CanvasGuides.IsOn = true; canvas.AddGuide(upright); }

    void Later()
    {
        if (!IsLoaded) return;
        PlayButton.Visibility = Ui.Vis(_canvas?.CanPlay == true);
        if (!ShowsProblems) return;
        _pause.Stop();
        _pause.Start();
    }

    void Check()
    {
        int me = ++_check;
        if (_canvas?.Objects is not { } now) { Show([]); return; }
        var found = (_versions?.Looks is { Count: > 0 } looks ? looks : [(null, now)]).SelectMany(l => CanvasCheck.Places(l.Objects, l.Set, HasSafeArea, size: _canvas.FrameSize)).ToList();
        CanvasCheck.Colors(now.ToList(), _versions?.Set, KnowsBehind ? _canvas.Back : null, _canvas.FrameSize, hard => DispatcherQueue.TryEnqueue(() => { if (me == _check) Show(found.Concat(hard).ToList()); }));
    }

    void Show(List<CanvasProblem> found)
    {
        if ((Lines.ItemsSource as List<CanvasProblem>)?.Select(p => (p.On, p.ToString())).SequenceEqual(found.Select(p => (p.On, p.ToString()))) == true) return;
        Lines.ItemsSource = found;
        Problems.Visibility = Ui.Vis(found.Count > 0);
        Count.Text = found.Count == 1 ? "1 problem" : $"{found.Count} problems";
        AutomationProperties.SetName(Problems, Count.Text);
        if (found.Count == 0) Open.Hide();
    }

    /// <summary>Shows the object with the problem on the screens that have it.</summary>
    void OnLine(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not CanvasProblem p || _canvas is not { } canvas) return;
        Open.Hide();
        if (_versions is { } bar && bar.Set != p.Set) bar.Choose(p.Set);
        if (canvas.Objects?.FirstOrDefault(o => o.Whole == p.On.Whole) is { } on) canvas.Selection.Only(on);
        canvas.Focus(FocusState.Programmatic);
    }

    void OnPlay(object sender, RoutedEventArgs e) => _canvas?.Play();
}
