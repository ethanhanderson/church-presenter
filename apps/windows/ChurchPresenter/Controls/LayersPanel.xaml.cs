using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls;

/// <summary>
/// Edits the output stack. ProPresenter has a fixed set of layers; here the operator adds text, shader, color wash
/// and video-box layers, sets any layer's opacity, and drags layers into a new order. Every change goes through
/// the live state, so it is in the history and a macro can do the same.
/// </summary>
public sealed partial class LayersPanel : UserControl
{
    public LiveState Live => LiveState.Current;

    public LayersPanel()
    {
        InitializeComponent();
        // A removed layer leaves no row to right-click, so the list itself offers the undo.
        LayerList.ContextFlyout = UndoMenu.Background("layers");
    }

    public static string[] ShaderNames => ShaderCatalog.Backgrounds.Select(s => s.Name).ToArray();
    public static string[] VideoNames => SourceCatalog.All.Where(e => e.Layer == "media" && !e.Missing).Select(e => e.Name).ToArray();
    public static double Percent(double opacity) => Math.Round(opacity * 100);
    public static string OpacityName(string name) => $"{name} opacity";
    public static string LockName(string name) => $"Lock {name}";
    public static string RowName(string name, string what) => $"{name}, {what}";
    public static string PlaceName(string name) => $"Place and blend of {name}";

    void OnToggleLock(object sender, RoutedEventArgs e)
    {
        if (Of(sender) is not { } l) return;
        Live.SetLocked(l.Key, !l.IsLocked);
        if (sender is ToggleButton t) t.IsChecked = l.IsLocked;
    }
    public static SolidColorBrush Swatch(string hex) => new(Ui.ParseColor(hex));

    static Layer? Of(object sender) => (sender as FrameworkElement)?.DataContext as Layer;

    void OnNewLayer(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string tag }) return;
        bool fills = tag == "Fills";
        if (!Enum.TryParse<LayerKind>(fills ? nameof(LayerKind.Video) : tag, out var kind)) return;
        int n = Live.Layers.Count(l => l.Kind == kind && l.Fills == fills) + 1;
        var name = kind switch { LayerKind.Color => "Wash", LayerKind.Video => fills ? "Live video" : "Interpreter", LayerKind.Shader => "Shader", LayerKind.Slides => "Second slides", _ => "Caption" };
        Live.AddLayer(n == 1 ? name : $"{name} {n}", kind, fills);
    }

    public static string TransitionGlyph => Pages.Edit.Glyphs.Transition;
    public static string TransitionTip(string name, Transition? own) => $"Transition of {name}: {own?.Text ?? "as all others"}";

    void OnTransition(object sender, RoutedEventArgs e) { if (Of(sender) is { } l) TransitionPicker.Open((FrameworkElement)sender, TransitionPlace.Of(l), side: FlyoutPlacementMode.Left); }

    void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Of(sender) is { IsCustom: true } l) Live.RemoveLayer(l.Key);
    }

    void OnToggleOn(object sender, RoutedEventArgs e)
    {
        if (Of(sender) is not { } l) return;
        if (Ui.IsTwice(l)) { }
        else if (l.IsOn) Live.Clear(l.Key);
        else if (l.Content.Length > 0) Live.SetLayer(l.Key, l.Content);
        if (sender is ToggleButton t) t.IsChecked = l.IsOn;
    }

    void OnTextCommit(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: Layer l } box && box.Text != l.Content) Live.PrepareLayer(l.Key, box.Text);
    }

    void OnTextKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) { OnTextCommit(sender, e); e.Handled = true; }
    }

    void OnPick(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { DataContext: Layer l, SelectedItem: string v } && v != l.Content) Live.PrepareLayer(l.Key, v);
    }

    // A drag rebuilds the row, and the binding can set the choice before the list: select it again once loaded.
    void OnPickLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ComboBox { DataContext: Layer l } box && !Equals(box.SelectedItem, l.Content)) box.SelectedItem = l.Content;
    }

    void OnColor(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (sender.Tag is not string key) return;
        var c = args.NewColor;
        var hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        if (Live.L(key).Content != hex) Live.PrepareLayer(key, hex);
    }

    void OnOpacity(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (Of(sender) is not { } l || Math.Abs(l.Opacity * 100 - e.NewValue) < 0.5) return;
        Live.SetOpacity(l.Key, e.NewValue / 100.0);
    }

    void OnDragCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) => Live.LayersReordered();
}
