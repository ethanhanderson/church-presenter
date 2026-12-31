using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>A fill in a list, with its place from the top.</summary>
public sealed class FillRow(FillList list, FillUse use) : Observable
{
    public FillList List => list;
    public FillUse Use { get => use; set => Set(ref use, value); }
    public int Place { get; set => Set(ref field, value); }
    public override string ToString() => use.Title;
}

/// <summary>The line of one fill. The list that holds the row makes the changes.</summary>
public sealed partial class FillLine : UserControl
{
    FillUse? _drawn;

    public FillLine()
    {
        InitializeComponent();
        Opacity100.Changed += (v, done) => Row?.List.Set(Row, "Change opacity", u => Strong(u, v / 100), done);
        Loaded += (_, _) => { if (!_hears) { _hears = true; ShaderSpeed.Changed += OnSpeed; } ShowNote(); };
        Unloaded += (_, _) => { if (_hears) { _hears = false; ShaderSpeed.Changed -= OnSpeed; } };
    }
    bool _hears;
    void OnSpeed() => DispatcherQueue.TryEnqueue(ShowNote);

    public FillRow? Row
    {
        get;
        set
        {
            if (field is not null) field.PropertyChanged -= OnRow;
            field = value;
            if (field is not null) field.PropertyChanged += OnRow;
            Show();
        }
    }
    void OnRow(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Show();

    /// <summary>The number that a color has as its opacity is in the color, where the picker shows it too.</summary>
    static double StrengthOf(FillUse u) => u.Opacity * (u.Kind == FillKind.Color && u.Color is { } c ? c.A / 255.0 : 1);
    static FillUse Strong(FillUse u, double to) => u.Kind == FillKind.Color && u.Color is { } c ? u with { Opacity = 1, Color = Color.FromArgb((byte)Math.Round(255 * to), c.R, c.G, c.B) } : u with { Opacity = to };

    void Show()
    {
        if (Row is not { } row) return;
        var use = row.Use;
        Title.Text = use.Title;
        Opacity100.Show(Math.Round(StrengthOf(use) * 100));
        EyeIcon.Glyph = ObjectList.EyeGlyph(!use.IsOn);
        Swatch.Opacity = Title.Opacity = use.IsOn ? 1 : 0.5;
        if (!use.Equals(_drawn)) { _drawn = use; Draw(use); }
        ShowNote();
        void Named(FrameworkElement on, string what, string id, string? tip)
        {
            AutomationProperties.SetName(on, what);
            AutomationProperties.SetAutomationId(on, $"{row.List.Id}{row.Place}{id}");
            if (tip is not null) ToolTipService.SetToolTip(on, tip);
        }
        Named(Open, $"{row.List.Thing} {row.Place}, {use.Title}", "", null);
        Named(Eye, $"{(use.IsOn ? "Hide" : "Show")} {row.List.Thing.ToLowerInvariant()} {row.Place}", "On", use.IsOn ? "Hide" : "Show");
        Named(Gone, $"Remove {row.List.Thing.ToLowerInvariant()} {row.Place}", "Remove", "Remove");
        if (!Opacity100.IsLoaded) AutomationProperties.SetAutomationId(Opacity100, $"{row.List.Id}{row.Place}Opacity");
    }

    void Draw(FillUse use)
    {
        Swatch.Child = null;
        if (use.Kind == FillKind.Color) Swatch.Background = new SolidColorBrush(use.Color ?? default);
        else if (use.IsGradient) Swatch.Background = BrushOf(use);
        else
        {
            Swatch.Background = null;
            object? of = use.Kind == FillKind.Material ? ShaderCatalog.FindEffect(ShaderUse.Shape, use.Name) : null;
            if (use.Kind != FillKind.Material && use.Name.Length > 0)
            {
                var slide = new ThemeSlide();
                slide.Objects.Add(new() { Kind = CanvasKind.Shape, W = 1920, H = 1080, Fill = default, Fills = new[] { use with { Opacity = 1, Blend = PictureBlend.Normal, IsOn = true } } });
                of = slide;
            }
            if (of is not null) Swatch.Child = new ItemImage { Item = of, Width = 34 };
        }
    }

    static Brush BrushOf(FillUse use)
    {
        GradientBrush brush;
        if (use.Kind == FillKind.Linear)
        {
            double a = use.Angle * Math.PI / 180, x = Math.Cos(a) / 2, y = Math.Sin(a) / 2;
            brush = new LinearGradientBrush { StartPoint = new(0.5 - x, 0.5 - y), EndPoint = new(0.5 + x, 0.5 + y) };
        }
        else
        {
            var round = new RadialGradientBrush { Center = new(use.X, use.Y), GradientOrigin = new(use.X, use.Y), RadiusX = use.Reach / 2, RadiusY = use.Reach / 2 };
            foreach (var s in use.Stops) round.GradientStops.Add(new() { Color = s.Color, Offset = s.At });
            return round;
        }
        foreach (var s in use.Stops) brush.GradientStops.Add(new() { Color = s.Color, Offset = s.At });
        return brush;
    }

    /// <summary>What there is to know about it: that it is gone, or slow on this graphics card.</summary>
    void ShowNote()
    {
        if (Row?.Use is not { } use) return;
        bool named = use.Kind is FillKind.Picture or FillKind.Shader or FillKind.Material && use.Name.Length > 0;
        bool there = !named || (use.Kind switch
        {
            FillKind.Picture => MediaBin.Find(use.Name) is { IsMissing: false },
            FillKind.Shader => ShaderCatalog.Find(use.Name) is not null || ShaderCatalog.FindEffect(ShaderUse.Background, use.Name) is not null,
            _ => ShaderCatalog.FindEffect(ShaderUse.Shape, use.Name) is not null,
        });
        var note = there ? ShaderSpeed.Note(ShaderCatalog.CodesOf(use)) : "This is not in the library any more, or its file is missing.";
        Mark.Visibility = Ui.Vis(note is not null);
        ToolTipService.SetToolTip(Head, note is null ? use.Title : $"{use.Title}\n{note}");
    }

    void OnOpen(object sender, RoutedEventArgs e) => Row?.List.Edit(Row, Open);
    void OnEye(object sender, RoutedEventArgs e) => Row?.List.Set(Row, Row.Use.IsOn ? "Hide fill" : "Show fill", u => u with { IsOn = !u.IsOn }, true);
    void OnGone(object sender, RoutedEventArgs e) => Row?.List.Remove(Row);

    void OnMenu(object? sender, object e)
    {
        Menu.Items.Clear();
        if (Row is not { } row) return;
        Menu.Items.Add(BinMenu.Command("Move up", "\uE74A", row.Place > 1, () => row.List.Move(row, -1)));
        Menu.Items.Add(BinMenu.Command("Move down", "\uE74B", row.Place < row.List.Count, () => row.List.Move(row, 1)));
        Menu.Items.Add(BinMenu.Command("Duplicate", "\uE8C8", true, () => row.List.Duplicate(row)));
        Menu.Items.Add(new MenuFlyoutSeparator());
        Menu.Items.Add(BinMenu.Command("Remove", "\uE74D", true, () => row.List.Remove(row)));
    }
}
