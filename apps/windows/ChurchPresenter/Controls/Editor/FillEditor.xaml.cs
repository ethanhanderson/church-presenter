using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Pages.Edit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The kind of one fill and its values. Ensures: Changed comes only from the user, with false while a value still moves. A kind that the
/// user goes back to is as it was, until the editor shows another fill.
/// </summary>
public sealed partial class FillEditor : UserControl
{
    static readonly (FillKind Kind, string Name)[] Kinds =
    [
        (FillKind.Color, "Color"), (FillKind.Linear, "Linear gradient"), (FillKind.Radial, "Radial gradient"),
        (FillKind.Picture, "Picture or video"), (FillKind.Shader, "Shader"), (FillKind.Material, "Glass and materials"),
    ];

    readonly Dictionary<FillKind, FillUse> _past = [];
    FillUse _use = FillUse.Of(Color.FromArgb(255, 255, 255, 255));
    bool _loading;

    public FillEditor()
    {
        InitializeComponent();
        At.Changed += (v, done) => Stops(Moved(s => s with { At = v / 100 }), done);
        MiddleX.Changed += (v, done) => Set(_use with { X = v / 100 }, done);
        MiddleY.Changed += (v, done) => Set(_use with { Y = v / 100 }, done);
        Reach.Changed += (v, done) => Set(_use with { Reach = v / 100 }, done);
        Angle.Changed += (v, done) => Set(_use with { Angle = v }, done);
    }

    public event Action<FillUse, bool>? Changed;
    /// <summary>The user opens a shader in the editor, so the flyout must close.</summary>
    public event Action? Leaves;

    /// <summary>The background that these fills are in; null on a slide. It cannot show itself.</summary>
    public Shader? Within { get => Gallery.Within; set => Gallery.Within = value; }

    /// <param name="glass">The fill can be a material.</param>
    public void Begin(FillUse use, bool glass)
    {
        _past.Clear();
        _loading = true;
        Kind.ItemsSource = Kinds.Where(k => glass || k.Kind != FillKind.Material).Select(k => k.Name).ToList();
        _loading = false;
        Load(use, true);
    }

    /// <summary>Shows the fill after a change from somewhere else, such as an undo.</summary>
    public void Show(FillUse use) { if (!use.Equals(_use)) Load(use, use.Kind != _use.Kind); }

    void Load(FillUse use, bool other)
    {
        _loading = true;
        _use = use;
        Kind.SelectedIndex = (int)use.Kind;
        Blend.SelectedIndex = (int)use.Blend;
        bool gallery = use.Kind is FillKind.Shader or FillKind.Material;
        Root.Width = gallery ? 440 : 312;
        GradientPanel.Visibility = Ui.Vis(use.IsGradient);
        Pane.Visibility = Ui.Vis(use.IsGradient || use.Kind == FillKind.Color);
        MediaPanel.Visibility = Ui.Vis(use.Kind == FillKind.Picture);
        GalleryPanel.Visibility = Ui.Vis(gallery);
        if (use.IsGradient)
        {
            Bar.Show(use.Stops);
            MiddleX.Show(use.X * 100);
            MiddleY.Show(use.Y * 100);
            Reach.Show(use.Reach * 100);
            Angle.Show(use.Angle);
            Angle.Visibility = Ui.Vis(use.Kind == FillKind.Linear);
            ShowStop();
        }
        else if (use.Kind == FillKind.Color) Pane.Show(use.Color ?? default);
        else if (use.Kind == FillKind.Picture)
        {
            Media.Content = use.Name.Length > 0 ? use.Name : "Choose…";
            Sizing.SelectedIndex = (int)use.Scale;
        }
        else
        {
            Gallery.Use = use.Kind == FillKind.Shader ? ShaderUse.Background : ShaderUse.Shape;
            Gallery.ShowsLibrary = use.Kind == FillKind.Shader;
            Gallery.Selected = use.Name;
            if (other) Gallery.Fill();
            var effect = use.Kind == FillKind.Material ? ShaderCatalog.FindEffect(ShaderUse.Shape, use.Name) : null;
            var own = use.Kind == FillKind.Shader ? ShaderCatalog.Find(use.Name) : null;
            Values.Show(own?.Inputs ?? effect?.Inputs ?? (use.Kind == FillKind.Shader ? ShaderCatalog.FindEffect(ShaderUse.Background, use.Name)?.Inputs : null) ?? [], use.Values);
            Open.Visibility = Ui.Vis(effect is not null || own is not null);
            Open.Content = own is not null ? $"Edit {own.Name}" : effect?.Category == ShaderCatalog.Mine ? "Edit this material" : "Make my own copy";
        }
        _loading = false;
    }

    ColorStop Chosen => _use.Stops[Math.Clamp(Bar.Chosen, 0, _use.Stops.Count - 1)];

    void ShowStop()
    {
        if (_use.Stops.Count == 0) return;
        At.Show(Chosen.At * 100);
        Pane.Show(Chosen.Color);
        RemoveStop.IsEnabled = _use.Stops.Count > 2;
    }

    // ---- Changes ----

    void Set(FillUse use, bool done)
    {
        if (_loading) return;
        Load(use, use.Kind != _use.Kind);
        Changed?.Invoke(use, done);
    }

    void Stops(IReadOnlyList<ColorStop> stops, bool done) => Set(_use with { Stops = stops }, done);
    ColorStop[] Moved(Func<ColorStop, ColorStop> change) => _use.Stops.Select((s, i) => i == Bar.Chosen ? change(s) : s).ToArray();

    void OnStops(IReadOnlyList<ColorStop> stops, bool done) => Stops(stops, done);
    void OnChosen() { if (_use.IsGradient) ShowStop(); }
    void OnReverse(object s, RoutedEventArgs e) => Stops(_use.Stops.Select(x => x with { At = Math.Round(1 - x.At, 3) }).ToArray(), true);
    void OnAddStop(object s, RoutedEventArgs e) => Bar.Add();
    void OnRemoveStop(object s, RoutedEventArgs e) => Bar.Remove();
    void OnColor(Color c) => Set(_use.IsGradient ? _use with { Stops = Moved(s => s with { Color = c }) } : _use with { Color = c }, false);
    void OnBlend(object s, SelectionChangedEventArgs e) { if (Blend.SelectedIndex is >= 0 and var v) Set(_use with { Blend = (PictureBlend)v }, true); }
    void OnScale(object s, SelectionChangedEventArgs e) { if (Sizing.SelectedIndex is >= 0 and var v) Set(_use with { Scale = (PictureScale)v }, true); }
    void OnValues(ShaderValues values) => Set(_use with { Values = values }, false);
    void OnMediaOpening(object? s, object e) => InsertMenus.Media(MediaMenu.Items, i => Set(_use with { Name = i.Name }, true));

    void OnPicked(EffectTile tile)
    {
        if (tile.Effect == ShaderCatalog.PlainShape) { To(FillKind.Color); return; }
        // The values of the old one have no use for another one.
        if (tile.Name != _use.Name) Set(_use with { Name = tile.Name, Values = ShaderValues.None }, true);
    }

    void OnKind(object s, SelectionChangedEventArgs e) { if (!_loading && Kind.SelectedIndex >= 0 && Kinds[Kind.SelectedIndex].Kind is var kind && kind != _use.Kind) To(kind); }

    void To(FillKind kind)
    {
        _past[_use.Kind] = _use;
        var next = _past.TryGetValue(kind, out var was) ? was : Made(kind);
        Set(next with { Opacity = _use.Opacity, Blend = _use.Blend, IsOn = _use.IsOn }, true);
    }

    /// <summary>A new fill of this kind, close to what is there now.</summary>
    FillUse Made(FillKind kind)
    {
        var color = _use.Color ?? (_use.Stops.Count > 0 ? _use.Stops[0].Color : _past.TryGetValue(FillKind.Color, out var plain) ? plain.Color!.Value : Color.FromArgb(255, 255, 255, 255));
        if (kind == FillKind.Color) return FillUse.Of(color);
        if (kind is FillKind.Linear or FillKind.Radial) return new(kind) { Stops = _use.IsGradient ? _use.Stops : new[] { new ColorStop(0, color), new ColorStop(1, Beside(color)) }, Angle = kind == FillKind.Linear ? 90 : 0 };
        // Something that shows at once. The gallery is there to change it.
        string First(ShaderUse use, string name) => (ShaderCatalog.FindEffect(use, name) ?? ShaderCatalog.Effects(use).First()).Name;
        return new(kind) { Name = kind switch { FillKind.Shader => First(ShaderUse.Background, "Aurora"), FillKind.Material => First(ShaderUse.Shape, "Frosted glass"), _ => "" } };
    }

    /// <summary>A darker color, or a lighter one for a dark color.</summary>
    static Color Beside(Color c)
    {
        double to = 0.3 * c.R + 0.59 * c.G + 0.11 * c.B > 70 ? 0 : 255;
        byte Mix(byte v) => (byte)Math.Round(v + (to - v) * 0.55);
        return Color.FromArgb(c.A, Mix(c.R), Mix(c.G), Mix(c.B));
    }

    /// <summary>A material of the app cannot change, so the library gets a copy, and this fill uses it.</summary>
    void OnOpen(object s, RoutedEventArgs e)
    {
        var shader = _use.Kind == FillKind.Shader ? ShaderCatalog.Find(_use.Name) : ShaderCatalog.All.FirstOrDefault(x => x.Use == ShaderUse.Shape && x.Name == _use.Name);
        if (shader is null)
        {
            if (ShaderCatalog.FindEffect(ShaderUse.Shape, _use.Name) is not { } effect) return;
            shader = ShaderCatalog.CopyOf(effect);
            Set(_use with { Name = shader.Name }, true);
        }
        Leaves?.Invoke();
        EditPage.Open(shader);
    }
}
