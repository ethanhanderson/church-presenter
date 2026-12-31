using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// A picture on top of the slides that stays while the slides change: a logo, a title bar, a video with a bug in the corner. It has
/// objects as a slide has, on a frame of 1920×1080. Several props can show at the same time.
/// </summary>
public sealed class PropItem : Observable, ISelectable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public PropItem() => Objects.CollectionChanged += (_, _) => Raise(nameof(Meta));

    bool _selected;
    [JsonIgnore] public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    string _name = "", _transition = "Dissolve", _collection = "";
    HorizontalAlignment _hAlign = HorizontalAlignment.Center;
    VerticalAlignment _vAlign = VerticalAlignment.Center;
    Color _editorBackground = Color.FromArgb(255, 0, 0, 0);
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(Tip)); } }
    /// <summary>The objects, the top one last.</summary>
    [Stored] public ObservableCollection<CanvasObject> Objects { get; } = [];
    /// <summary>The group of props that it is in, on the Show page; empty for none.</summary>
    [SkipEmpty] public string Collection { get => _collection; set { if (Set(ref _collection, value.Trim())) Raise(nameof(Meta)); } }
    /// <summary>Its collection, and what is on it.</summary>
    public string Meta => string.Join(" · ", new[] { Collection, Objects.Count == 1 ? "1 object" : $"{Objects.Count} objects" }.Where(t => t.Length > 0));
    /// <summary>The side of the screen that the objects keep their distance to, on a screen that is not 16:9. So a logo stays in its corner.</summary>
    public HorizontalAlignment HAlign { get => _hAlign; set => Set(ref _hAlign, value); }
    public VerticalAlignment VAlign { get => _vAlign; set => Set(ref _vAlign, value); }
    /// <summary>The name of the transition that brings the prop, and its length.</summary>
    public string Transition { get => _transition; set => Set(ref _transition, value); }
    public double TransitionSeconds { get; set => Set(ref field, Math.Clamp(value, 0, Data.Transition.Longest)); } = 0.3;
    public ShaderValues? TransitionValues { get; set => Set(ref field, value); }
    [JsonIgnore] public Transition Move { get => new(Transition, TransitionSeconds, TransitionValues); set => (Transition, TransitionSeconds, TransitionValues) = (value.Name, value.Seconds, value.Values); }
    /// <summary>Drawn behind the prop in the editor only, to see it better. Never on a screen.</summary>
    public Color EditorBackground { get => _editorBackground; set => Set(ref _editorBackground, value); }
    bool _live;
    [JsonIgnore] public bool IsLive { get => _live; set { if (Set(ref _live, value)) { Raise(nameof(LiveVisibility)); Raise(nameof(SpokenName)); Raise(nameof(Tip)); Raise(nameof(Status)); Raise(nameof(Counting)); } } }
    public string SpokenName => IsLive ? $"{Name}, on screen" : Name;
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;
    public string Tip => Counting ? $"{Name} is on and clears in {Span(ClearsIn)}. Click to clear it now." : IsLive ? $"{Name} is on. Click to clear it."
        : ClearsAtEnd && VideoSeconds > 0 ? $"Show {Name} until its video ends" : AutoClear > 0 ? $"Show {Name} for {Span(AutoClear)}" : $"Show {Name}";

    double _auto, _left;
    bool _atEnd;
    /// <summary>Seconds the prop stays before it clears by itself; 0 for until cleared. Set it on air through <see cref="LiveState.SetPropAutoClear"/>.</summary>
    public double AutoClear { get => _auto; set { if (Set(ref _auto, value)) { Raise(nameof(Tip)); Raise(nameof(AutoVisibility)); } } }
    /// <summary>It clears when its longest video is over, and the video plays once. A prop without a video uses AutoClear.</summary>
    [SkipUsual(false)] public bool ClearsAtEnd { get => _atEnd; set { if (Set(ref _atEnd, value)) { Raise(nameof(Tip)); Raise(nameof(AutoVisibility)); } } }
    /// <summary>The seconds of its longest video, or 0.</summary>
    [JsonIgnore] public double VideoSeconds => ShaderCatalog.MediaIn(Objects).Select(MediaBin.Find).Where(i => i is { Kind: MediaKind.Video, IsMissing: false }).Select(i => i!.ToCue().Duration).DefaultIfEmpty().Max();
    /// <summary>Seconds left on air, while it counts down.</summary>
    [JsonIgnore] public double ClearsIn { get => _left; set { if (Set(ref _left, value)) { Raise(nameof(Status)); Raise(nameof(Counting)); } } }
    public bool Counting => IsLive && ClearsIn > 0;
    public Visibility AutoVisibility => AutoClear > 0 || ClearsAtEnd ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Live info only: the countdown while the prop is up.</summary>
    public string Status => Counting ? Span(ClearsIn) : "";
    public static string Span(double s) => s >= 60 ? $"{(int)s / 60}:{(int)s % 60:00}" : $"{s:0} s";
}

/// <summary>A prop on the props layer. One that is not on has just left, and the screens fade it out.</summary>
/// <param name="Left">Seconds before it clears by itself; 0 when it stays.</param>
public sealed record LiveProp(string Name, bool IsOn = true, double Left = 0);

/// <summary>The props of the open library, shared by the panel, the editor and the output views.</summary>
public static class PropCatalog
{
    public static List<PropItem> All { get; } = [];
    public static PropItem? Find(string name) => All.FirstOrDefault(p => p.Name == name);
    public static IEnumerable<string> Collections => All.Select(p => p.Collection).Where(c => c.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>One box with words in it, or without them. The corner is where it stays on a screen of another shape.</summary>
    public static PropItem Box(string name, string words, Color fill, double x, double y, double w, double h, HorizontalAlignment across, VerticalAlignment down, Color? ink = null) => new()
    {
        Name = name, HAlign = across, VAlign = down,
        Objects =
        {
            new CanvasObject
            {
                Kind = words.Length > 0 ? CanvasKind.Text : CanvasKind.Shape, Name = words.Length > 0 ? words : "Box", Text = words, X = x, Y = y, W = w, H = h, Fill = fill, TextColor = ink ?? Color.FromArgb(255, 255, 255, 255),
                CornerRadius = 24, FontSize = Math.Min(h * 0.5, 72), Bold = true, Shadow = false, ScaleToFit = false,
            },
        },
    };

    /// <summary>The props a new library starts with.</summary>
    public static List<PropItem> Samples() =>
    [
        Box("Lower-third logo", "NCBF", C(0x2563eb), 144, 792, 480, 144, HorizontalAlignment.Left, VerticalAlignment.Bottom),
        Box("LIVE bug", "LIVE", C(0xdc2626), 1536, 120, 264, 120, HorizontalAlignment.Right, VerticalAlignment.Top),
        Box("Giving QR", "QR", C(0xf5f5f5), 1512, 672, 264, 264, HorizontalAlignment.Right, VerticalAlignment.Bottom, C(0x111111)),
        Box("Sermon title bar", "Grace Upon Grace", C(0x0f766e), 240, 792, 1440, 168, HorizontalAlignment.Center, VerticalAlignment.Bottom),
        Box("Lyrics backdrop", "", Color.FromArgb(110, 0, 0, 0), 96, 96, 1728, 888, HorizontalAlignment.Center, VerticalAlignment.Center),
        Box("Speaker name", "Pastor Dan Reyes", C(0x7c3aed), 144, 648, 840, 168, HorizontalAlignment.Left, VerticalAlignment.Bottom),
    ];
}
