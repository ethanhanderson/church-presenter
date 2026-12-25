using System.Text.Json.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>A prop with its placement on a 160×90 thumbnail of the output.</summary>
public sealed class PropItem : Observable, ISelectable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    bool _selected;
    [JsonIgnore] public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    // Editable in the Props editor. The placement is an anchor (HAlign, VAlign) and a margin from it, so a corner
    // prop stays in its corner on any screen size. Units are 1/12 of an output pixel on a 1920×1080 frame (160×90).
    string _name = "", _mark = "", _transition = "Dissolve";
    double _w, _h;
    Thickness _place;
    HorizontalAlignment _hAlign;
    VerticalAlignment _vAlign;
    Color _fill, _markColor = Color.FromArgb(255, 255, 255, 255), _editorBackground = Color.FromArgb(255, 0, 0, 0);
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(Tip)); } }
    /// <summary>Where the prop is on the screen, such as "Bottom left".</summary>
    public string Meta => (VAlign, HAlign) switch
    {
        (VerticalAlignment.Center, HorizontalAlignment.Center) => "Center",
        (VerticalAlignment.Center, _) => HAlign.ToString(),
        (_, HorizontalAlignment.Center) => VAlign.ToString(),
        _ => $"{VAlign} {HAlign.ToString().ToLowerInvariant()}",
    };
    /// <summary>The words on the prop.</summary>
    public string Mark { get => _mark; set => Set(ref _mark, value); }
    public Color FillColor { get => _fill; set { if (Set(ref _fill, value)) Raise(nameof(Fill)); } }
    public Brush Fill => new SolidColorBrush(FillColor);
    public Color MarkColor { get => _markColor; set => Set(ref _markColor, value); }
    public double W { get => _w; set => Set(ref _w, Math.Max(1, value)); }
    public double H { get => _h; set => Set(ref _h, Math.Max(1, value)); }
    public Thickness Place { get => _place; set => Set(ref _place, value); }
    public HorizontalAlignment HAlign { get => _hAlign; set { if (Set(ref _hAlign, value)) Raise(nameof(Meta)); } }
    public VerticalAlignment VAlign { get => _vAlign; set { if (Set(ref _vAlign, value)) Raise(nameof(Meta)); } }
    /// <summary>The name of the transition that brings the prop, and its length.</summary>
    public string Transition { get => _transition; set => Set(ref _transition, value); }
    public double TransitionSeconds { get; set => Set(ref field, Math.Clamp(value, 0, Data.Transition.Longest)); } = 0.3;
    public ShaderValues? TransitionValues { get; set => Set(ref field, value); }
    [JsonIgnore] public Transition Move { get => new(Transition, TransitionSeconds, TransitionValues); set => (Transition, TransitionSeconds, TransitionValues) = (value.Name, value.Seconds, value.Values); }
    IReadOnlyList<FilterUse> _filters = [];
    /// <summary>The filters on the prop, the first one first. A change is a new list.</summary>
    [SkipEmpty] public IReadOnlyList<FilterUse> Filters { get => _filters; set { if (_filters.SequenceEqual(value ?? [])) return; _filters = value?.ToArray() ?? []; Raise(nameof(Filters)); } }
    /// <summary>Drawn behind the prop in the editor only, to see it better. Never on a screen.</summary>
    public Color EditorBackground { get => _editorBackground; set => Set(ref _editorBackground, value); }
    bool _live;
    [JsonIgnore] public bool IsLive { get => _live; set { if (Set(ref _live, value)) { Raise(nameof(LiveVisibility)); Raise(nameof(Tip)); Raise(nameof(Status)); Raise(nameof(Counting)); } } }
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;
    public string Tip => Counting ? $"{Name} is on and clears in {Span(ClearsIn)}. Click to clear it now." : IsLive ? $"{Name} is on. Click to clear it." : AutoClear > 0 ? $"Show {Name} for {Span(AutoClear)}" : $"Show {Name}";

    double _auto, _left;
    /// <summary>Seconds the prop stays before it clears by itself; 0 for until cleared. Set it on air through <see cref="LiveState.SetPropAutoClear"/>.</summary>
    public double AutoClear { get => _auto; set { if (Set(ref _auto, value)) { Raise(nameof(Tip)); Raise(nameof(AutoVisibility)); } } }
    /// <summary>Seconds left on air, while it counts down.</summary>
    [JsonIgnore] public double ClearsIn { get => _left; set { if (Set(ref _left, value)) { Raise(nameof(Status)); Raise(nameof(Counting)); } } }
    public bool Counting => IsLive && ClearsIn > 0;
    public Visibility AutoVisibility => AutoClear > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Live info only: the countdown while the prop is up. Placement and screens show in the thumbnail.</summary>
    public string Status => Counting ? Span(ClearsIn) : "";
    public static string Span(double s) => s >= 60 ? $"{(int)s / 60}:{(int)s % 60:00}" : $"{s:0} s";
}

/// <summary>The props of the open library, shared by the panel, the editor and the output views.</summary>
public static class PropCatalog
{
    public static List<PropItem> All { get; } = [];
    public static PropItem? Find(string name) => All.FirstOrDefault(p => p.Name == name);

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>The props a new library starts with.</summary>
    public static List<PropItem> Samples() =>
    [
        new() { Name = "Lower-third logo", Mark = "NCBF", FillColor = C(0x2563eb), W = 40, H = 12, Place = new(12, 0, 0, 12), HAlign = HorizontalAlignment.Left, VAlign = VerticalAlignment.Bottom },
        new() { Name = "LIVE bug", Mark = "LIVE", FillColor = C(0xdc2626), W = 22, H = 10, Place = new(0, 10, 10, 0), HAlign = HorizontalAlignment.Right, VAlign = VerticalAlignment.Top },
        new() { Name = "Giving QR", Mark = "QR", MarkColor = Color.FromArgb(255, 0x11, 0x11, 0x11), FillColor = C(0xf5f5f5), W = 22, H = 22, Place = new(0, 0, 12, 12), HAlign = HorizontalAlignment.Right, VAlign = VerticalAlignment.Bottom },
        new() { Name = "Sermon title bar", Mark = "Grace Upon Grace", FillColor = C(0x0f766e), W = 120, H = 14, Place = new(0, 0, 0, 10), HAlign = HorizontalAlignment.Center, VAlign = VerticalAlignment.Bottom },
        new() { Name = "Lyrics backdrop", Mark = "", FillColor = Color.FromArgb(110, 0, 0, 0), W = 144, H = 74, Place = new(0), HAlign = HorizontalAlignment.Center, VAlign = VerticalAlignment.Center },
        new() { Name = "Speaker name", Mark = "Pastor Dan Reyes", FillColor = C(0x7c3aed), W = 70, H = 14, Place = new(12, 0, 0, 22), HAlign = HorizontalAlignment.Left, VAlign = VerticalAlignment.Bottom },
    ];
}
