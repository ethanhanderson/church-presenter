using ChurchPresenter.Storage;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>Minimal change notification, so the prototype needs no MVVM package.</summary>
public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
    protected void Raise(string? name)
    {
        OnChanged(name);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
    /// <summary>Runs after a change and before the listeners hear of it.</summary>
    protected virtual void OnChanged(string? name) { }
    /// <summary>A memberwise copy shares the original's listeners; a copy calls this so it starts with none.</summary>
    protected void DetachHandlers() => PropertyChanged = null;
}

/// <summary>One output layer. Stack order is the order of <see cref="LiveState.Layers"/>, top first.</summary>
/// <summary>
/// What a layer draws. The first six are the built-in layers. The rest are layers the operator adds:
/// ProPresenter has a fixed set of layers; here a church can add, for example, a second video layer for a sign
/// language interpreter, a color wash to dim everything, a shader layer, a ticker of text, or another layer of slides.
/// Stage is built in too. The library stores the numbers, so it stands at the end.
/// </summary>
public enum LayerKind { Messages, Props, Announcements, Slide, Media, Audio, Text, Shader, Color, Video, Slides, Stage }

/// <summary>
/// Where a layer is on the screen, as parts of its width and height from 0 to 1. The content fills the area as it fills a screen of
/// that shape, so words stay whole and nothing is pulled.
/// </summary>
public sealed record LayerArea(double X = 0, double Y = 0, double Width = 1, double Height = 1)
{
    public const double Least = 0.02;
    /// <summary>The area is on the screen and large enough to see. The small number is for sums of parts, such as 0.7 and 0.3.</summary>
    [JsonIgnore] public bool IsValid => X >= 0 && Y >= 0 && Width >= Least && Height >= Least && X + Width <= 1 + 1e-6 && Y + Height <= 1 + 1e-6;
    /// <summary>The nearest area that is valid, or null for the whole screen.</summary>
    public static LayerArea? Of(double x, double y, double width, double height)
    {
        var a = new LayerArea(0, 0, Math.Clamp(width, Least, 1), Math.Clamp(height, Least, 1));
        a = a with { X = Math.Round(Math.Clamp(x, 0, 1 - a.Width), 4), Y = Math.Round(Math.Clamp(y, 0, 1 - a.Height), 4) };
        return a == new LayerArea() ? null : a;
    }
}

public sealed class Layer : Observable
{
    public string Key { get; init; } = "";
    string _name = "";
    public string Name { get => _name; set { if (Set(ref _name, value)) { Raise(nameof(ToolTip)); if (Kind == LayerKind.Slides) LiveState.Current.PlacesChanged(); } } }
    public string Glyph { get; init; } = "";
    public LayerKind Kind { get; init; }
    /// <summary>The clear button of the Show page that has this layer. Words that stay while the slides change, such as captions, are graphics.</summary>
    public LayerFamily Family => Kind switch
    {
        LayerKind.Slide or LayerKind.Slides or LayerKind.Stage => LayerFamily.Slides,
        LayerKind.Media or LayerKind.Video or LayerKind.Shader or LayerKind.Color => LayerFamily.Media,
        LayerKind.Audio => LayerFamily.Audio,
        _ => LayerFamily.Graphics,
    };
    public bool IsCustom => IsOwn(Kind);
    /// <summary>True for a kind that the user can add.</summary>
    public static bool IsOwn(LayerKind kind) => kind is >= LayerKind.Text and not LayerKind.Stage;
    /// <summary>It shows the slides of presentations, so it has a live slide of its own.</summary>
    public bool TakesSlides => Kind is LayerKind.Slide or LayerKind.Announcements or LayerKind.Slides or LayerKind.Stage;
    /// <summary>A step or a script can put something on it by name. A layer of slides gets its content from the presentations that go there.</summary>
    public bool TakesContent => IsCustom && Kind != LayerKind.Slides;
    /// <summary>What it shows comes with a transition, and the layer can have a usual one. The Show page has those of the slide and the media layer, and each prop has its own.</summary>
    public bool HasTransition => Kind is LayerKind.Announcements or LayerKind.Slides or LayerKind.Video or LayerKind.Shader;
    public bool IsText => Kind == LayerKind.Text;
    public bool IsShader => Kind == LayerKind.Shader;
    public bool IsColor => Kind == LayerKind.Color;
    public bool IsVideo => Kind == LayerKind.Video;
    public string KindName => Kind switch
    {
        LayerKind.Text => "Text", LayerKind.Shader => "GPU shader", LayerKind.Color => "Color wash", LayerKind.Video => Fills ? "Live video" : "Video box", LayerKind.Slides => "Slides",
        LayerKind.Stage => "Built in · stage screens", LayerKind.Audio => "Built in · audio", _ => "Built in",
    };
    double _opacity = 1;
    /// <summary>How strongly the layer shows, 0 to 1. Every layer has it, so a lower third can sit at 80% over video.</summary>
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0, 1)); }
    LayerArea? _area;
    /// <summary>Its place on the screen; null for all of it.</summary>
    public LayerArea? Area { get => _area; set { if (Set(ref _area, value == new LayerArea() ? null : value)) Raise(nameof(Line)); } }
    PictureBlend _blend;
    /// <summary>How it mixes with the layers below it.</summary>
    public PictureBlend Blend { get => _blend; set { if (Set(ref _blend, value)) Raise(nameof(Line)); } }
    Transition? _transition;
    /// <summary>The usual transition of what comes on this layer; null for the one of all slides, or of all media.</summary>
    public Transition? Transition { get => _transition; set { if (Set(ref _transition, value)) Raise(nameof(Line)); } }
    /// <summary>The kind, and what is not usual about its place, blend and transition.</summary>
    public string Line => string.Join(" · ", new[] { KindName, Area is { } a ? $"{a.Width * 100:0} × {a.Height * 100:0} %" : "", Blend == PictureBlend.Normal ? "" : BlendName(Blend), Transition?.Text ?? "" }.Where(t => t.Length > 0));
    public static string BlendName(PictureBlend b) => b == PictureBlend.SoftLight ? "Soft light" : b.ToString();
    bool _fills;
    /// <summary>For a video layer: the picture fills the place of the layer, as a camera behind the words does. Else it is a small box with a border.</summary>
    public bool Fills { get => _fills; set { if (Set(ref _fills, value)) { Raise(nameof(KindName)); Raise(nameof(Line)); } } }
    /// <summary>For the messages layer: the theme slide that the message on it looks like; empty for the plain look.</summary>
    public string MessageTheme { get; set; } = "";
    double _fade;
    /// <summary>Seconds the next opacity change takes on screen. A macro sets it to fade a layer in or out.</summary>
    public double FadeSeconds { get => _fade; set => Set(ref _fade, value); }
    public static string KindGlyph(LayerKind k) => k switch
    {
        LayerKind.Text => "\uE8D2", LayerKind.Shader => "\uE790", LayerKind.Color => "\uE706", LayerKind.Video => "\uE714", LayerKind.Slides => "\uE786", _ => "\uE81E",
    };
    /// <summary>The command that clears this layer, for its key; empty for a layer that the user added.</summary>
    public string Command { get; init; } = "";
    public string Shortcut => Command.Length > 0 ? Shortcuts.KeyOf(Command) : "";
    public void KeyChanged() => Raise(nameof(ToolTip));
    public bool IsVisual { get; init; } = true;

    string _content = "";
    public string Content { get => _content; set { if (Set(ref _content, value)) Raise(nameof(ToolTip)); } }

    bool _isOn;
    public bool IsOn { get => _isOn; set { if (Set(ref _isOn, value)) Raise(nameof(ToolTip)); } }

    /// <summary>The slide layer follows the slides, so only the other layers lock.</summary>
    public bool CanLock => Key != "slide";
    bool _locked;
    /// <summary>
    /// A locked layer keeps what it shows: slide actions, macros and Clear all leave it alone.
    /// Its own clear button still clears it, because that is the operator asking for exactly this layer.
    /// </summary>
    public bool IsLocked { get => _locked; set { if (Set(ref _locked, value)) Raise(nameof(ToolTip)); } }
    LayerCue? _held;
    /// <summary>The last cue a lock stopped. The operator can play it from the clear bar.</summary>
    public LayerCue? Held { get => _held; set { if (Set(ref _held, value)) Raise(nameof(ToolTip)); } }

    public string ToolTip => (IsOn
        ? $"Clear {Name}{(Shortcut.Length > 0 ? $" ({Shortcut})" : "")}\n{Content}"
        : $"{Name}: empty") + (IsLocked ? "\nLocked" : "") + (Held is { } h ? $"\nHeld: {h.Title}" : "");
}

/// <summary>
/// A cue is one card with no words. Its actions run in order when it goes live, and it leaves each layer that they do not name as it is.
/// </summary>
public enum ItemKind { Song, Presentation, Scripture, Media, Cue }

/// <summary>
/// The layer that shows the slides of a presentation. Their media actions play on the media or the audio layer. Own is a layer of slides
/// that the user added. Stage is for the people on the stage only: the audience screens and the sound stay as they are.
/// </summary>
public enum Destination { Slide, Announcements, Stage, Own }

/// <summary>One slide of a service item. Media items have one card that plays the file.</summary>
public sealed class Slide : Observable
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    [JsonIgnore] public ServiceItem Item { get; set; } = null!;
    int _number;
    string _group = "", _text = "", _label = "", _hotKey = "";
    Color _groupColor;
    bool _enabled = true;
    [JsonIgnore] public int Number { get => _number; set { if (Set(ref _number, value)) { Raise(nameof(NumberText)); Raise(nameof(Label)); } } }
    public string Group { get => _group; set { if (Set(ref _group, value)) Raise(nameof(Label)); } }
    /// <summary>The words. The Edit page writes them through the slide's words object; see <see cref="CanvasObject.Owner"/>.</summary>
    public string Text
    {
        get => _text;
        set { if (Set(ref _text, value) && _objects?.FirstOrDefault(o => o.IsSlideText) is { } t && t.Text != value) t.Text = value; }
    }
    public Color GroupColor { get => _groupColor; set => Set(ref _groupColor, value); }
    /// <summary>An optional label for the card, as ProPresenter's slide label.</summary>
    public string SlideLabel { get => _label; set => Set(ref _label, value); }
    /// <summary>A disabled slide is skipped by Next and Previous in the show.</summary>
    public bool IsEnabled { get => _enabled; set => Set(ref _enabled, value); }
    /// <summary>The letter or digit that takes this slide live, in its own presentation only; empty for none. See <see cref="Shortcuts.SlideFor"/>.</summary>
    public string HotKey { get => _hotKey; set { if (Set(ref _hotKey, value)) Raise(nameof(KeyText)); } }
    /// <summary>The hot key as the app uses it: a capital letter or a digit. Empty also for an old text that is no key.</summary>
    public string KeyText => Shortcuts.SlideKey(_hotKey)?.ToString() ?? "";
    ObservableCollection<CanvasObject>? _objects;
    /// <summary>The marks of the words, or null while the slide has no objects yet.</summary>
    internal IReadOnlyList<TextMark>? Marks => _objects?.FirstOrDefault(o => o.IsSlideText)?.Marks;
    /// <summary>The objects on the slide, top last. Made on first use, with the words object first.</summary>
    [JsonIgnore] public ObservableCollection<CanvasObject> Objects => _objects ??= [CanvasObject.SlideText(this)];
    /// <summary>False while nobody asked for the objects of a slide that has only the usual words.</summary>
    internal bool HasObjects => _objects is not null;
    /// <summary>The size of the frame that the objects are on.</summary>
    internal SlideSize Size => Item?.Size ?? SlideSize.Normal;
    /// <summary>
    /// The objects as they are stored: none while they are the default, which can be made again. A slide that a screen drew
    /// has the default objects too, and that must not count as an edit of the presentation.
    /// </summary>
    [JsonInclude, JsonPropertyName("Objects")] internal ObservableCollection<CanvasObject>? StoredObjects
    {
        get => _objects is [{ IsSlideText: true } words] && ContentJson.Write(words) == ContentJson.Write(CanvasObject.SlideText(this)) ? null : _objects;
        set { _objects = value; if (value?.FirstOrDefault(o => o.IsSlideText) is { } words) words.Owner = this; }
    }
    public Color BgA { get; set => Set(ref field, value); }
    public Color BgB { get; set => Set(ref field, value); }
    public bool IsMedia { get; set; }
    /// <summary>
    /// The slide has no background of its own: what is on the layers behind it shows through on the screens.
    /// Thumbnails draw a checkerboard there, or the operator's thumbnail background color.
    /// </summary>
    public bool IsTransparent { get; set => Set(ref field, value); }
    /// <summary>How this slide comes on, wherever it plays; null for the transition of its presentation.</summary>
    public Transition? Transition { get; set => Set(ref field, value); }
    /// <summary>The seconds that this slide stays before the next one comes by itself; 0 waits for the operator, and null is the time of its presentation.</summary>
    public int? Seconds { get; set => Set(ref field, value); }
    /// <summary>The media action that fires with this slide, if any. Its picture shows behind the slide in the thumbnail.</summary>
    public SlideMedia? Media { get; set => Set(ref field, value); }
    /// <summary>The other actions that fire, in order, after the words and the media action when the slide goes live.</summary>
    [JsonIgnore] public SlideActionList Actions { get; } = new();
    [JsonInclude, JsonPropertyName("Actions")] internal MacroStep[]? StoredActions
    {
        get => Actions.Count == 0 ? null : [.. Actions.Steps];
        set { foreach (var step in value ?? []) if (step is ISlideAction) Actions.InsertExisting(Actions.Count, step); }
    }
    /// <summary>A shader of the library that is behind the slide's objects, by name; empty for none. It goes when the slide goes.</summary>
    public string Shader { get; set => Set(ref field, value); } = "";
    /// <summary>The theme slide that somebody chose for this slide alone, as "Theme/Slide"; empty for the one that its presentation gives it.</summary>
    [SkipEmpty] public string Theme { get; set => Set(ref field, value); } = "";
    public string Label => $"{Number} · {Group}";
    public string NumberText => Number.ToString();
    /// <summary>An operator note, shown in Table view only. Never sent to a screen.</summary>
    public string Notes { get; set; } = "";
    /// <summary>The first slide of a run of one group, in the order the slides are written. The show has its own order: see LiveState.StartsGroup.</summary>
    public bool IsGroupStart => Number == 1 || Item.Slides[Number - 2].Group != Group;

    /// <summary>Takes everything from another copy of the same slide. Ensures: this stays the same object, so a live slide stays live.</summary>
    public void CopyFrom(Slide other)
    {
        Text = other.Text; Group = other.Group; GroupColor = other.GroupColor; SlideLabel = other.SlideLabel; IsEnabled = other.IsEnabled;
        HotKey = other.HotKey; Media = other.Media; Transition = other.Transition; Seconds = other.Seconds; Shader = other.Shader; Notes = other.Notes; Theme = other.Theme;
        BgA = other.BgA; BgB = other.BgB; IsMedia = other.IsMedia; IsTransparent = other.IsTransparent;
        // The editor and its undo steps hold the objects, so those stay the same objects too.
        if (_objects is null) StoredObjects = other.StoredObjects;
        else if (_objects != other._objects)
        {
            ContentCopy.List(_objects, other.Objects);
            foreach (var words in _objects.Where(o => o.IsSlideText)) { words.Owner = this; words.Text = _text; }
        }
        if (ContentJson.Write(Actions.Steps) == ContentJson.Write(other.Actions.Steps)) return;
        foreach (var step in Actions.Steps.ToList()) Actions.Remove(step);
        StoredActions = other.StoredActions;
    }
}

public enum MediaKind { Video, Image, Audio, Shader, Input }

/// <summary>
/// A media action on a slide: the name of the media bin item it plays. What the item is now (its length, its picture, or
/// that its file is missing) comes from the bin, so a change there shows on every slide.
/// </summary>
public sealed record SlideMedia(MediaKind Kind, string Name)
{
    SourceCatalog.Entry? Source => SourceCatalog.Find(Name);
    public bool IsMissing => Source is not { Missing: false };
    public string Length => Source?.Length ?? "";
    /// <summary>A still for the thumbnail; empty for audio, or when the file is missing.</summary>
    public string Picture => Source is { Missing: false } e ? e.Cue.Picture : "";
    public string Glyph => Kind switch { MediaKind.Video => "\uE714", MediaKind.Image => "\uEB9F", MediaKind.Shader => "\uE790", MediaKind.Input => "\uE722", _ => "\uE8D6" };
    public string KindName => Kind switch { MediaKind.Video => "Video", MediaKind.Image => "Image", MediaKind.Shader => "Shader", MediaKind.Input => "Live input", _ => "Audio" };
}

public sealed class ServiceItem : Observable, IContent
{
    /// <summary>The presentation's id. When a service plays one presentation twice, both items have the same id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string IContent.Name { get => Title; set => Title = value; }
    public string Title { get; set; } = "";
    /// <summary>The icon that older versions stored. Nothing shows it: <see cref="Icon"/> does. It stays as it was read, or an item would count as edited when it opens.</summary>
    public string Glyph { get; init; } = "";
    /// <summary>The icon of its kind; for a media item, the one of its file.</summary>
    public string Icon => IsUnreadable ? "\uE7BA" : IsToDo ? ToDoGlyph : Kind == ItemKind.Media && Slides.FirstOrDefault()?.Media is { } media ? media.Glyph : IconOf(Kind);
    public static string IconOf(ItemKind kind) => kind switch { ItemKind.Song => "\uEC4F", ItemKind.Scripture => "\uE82D", ItemKind.Cue => "\uE945", _ => "\uE8A5" };
    /// <summary>True for an item that stands in the place of one that the library cannot read. It is not public, so it is not stored.</summary>
    internal bool IsUnreadable { get; init; }
    string _detail = "";
    public string Detail
    {
        get => Kind != ItemKind.Media ? _detail : IsMissing ? "Missing" : Slides.FirstOrDefault()?.Media?.Length ?? "";
        set => _detail = value;
    }
    /// <summary>The service section that holds the item; "Library" for an item opened from the library and not in the service.</summary>
    [JsonIgnore] public string Section { get; set; } = "";
    public ItemKind Kind { get; init; }
    string _arrangement = "";
    /// <summary>The arrangement the Show page plays, by name. It belongs to the service: each service can play the same song its own way.</summary>
    [JsonIgnore] public string Arrangement { get => _arrangement; set { if (Set(ref _arrangement, value)) { Raise(nameof(OutlineDetail)); Raise(nameof(SpokenName)); } } }
    /// <summary>The arrangement a service plays when it did not choose one: the one marked in the library.</summary>
    public Guid? DefaultArrangement { get; set; }
    /// <summary>The item's arrangements; empty until <see cref="SongEdit.EnsureArrangements"/> makes them.</summary>
    [Stored] public ObservableCollection<SongArrangement> Arrangements { get; } = [];
    /// <summary>The groups the item had after its last edit, so the next edit can tell which group is new.</summary>
    public IReadOnlyList<string>? KnownGroups { get; set; }
    string _theme = "";
    /// <summary>
    /// The theme of the item; empty for none. "Theme" gives each slide the theme slide that is for its group or kind, and "Theme/Slide" gives all of
    /// them this one. See <see cref="ThemeCatalog.For"/>.
    /// </summary>
    public string Theme { get => _theme; set => Set(ref _theme, value); }
    /// <summary>The size of its slides, in the units of their objects. <see cref="SlideSize.Change"/> changes it with the objects.</summary>
    [SkipUsual(1920d)] public double Width { get; set => Set(ref field, SlideSize.Side(value, 1920)); } = 1920;
    [SkipUsual(1080d)] public double Height { get; set => Set(ref field, SlideSize.Side(value, 1080)); } = 1080;
    internal SlideSize Size { get => new(Width, Height); set => (Width, Height) = (value.W, value.H); }
    /// <summary>How its slides come on; null for the transition of all slides.</summary>
    public Transition? Transition { get; set => Set(ref field, value); }
    /// <summary>The seconds that each slide stays before the next one comes by itself; 0 waits for the operator. A slide can have its own time.</summary>
    [SkipUsual(0)] public int Seconds { get; set => Set(ref field, value); }
    /// <summary>After the last slide the first one comes again, when the slides go on by themselves.</summary>
    [SkipUsual(false)] public bool Loops { get; set => Set(ref field, value); }
    /// <summary>A cue that only keeps the place of something that is not ready, such as the song of a guest. It does nothing, and the arrow keys pass it.</summary>
    [SkipUsual(false)] public bool IsToDo { get; set; }
    internal const string ToDoGlyph = "\uE9D5";
    /// <summary>The longest time of a slide, one hour.</summary>
    public const int LongestSeconds = 3600;
    /// <summary>Raised after an edit changes the item's slides, their order or their words.</summary>
    public event Action? SlidesChanged;
    public void RaiseSlidesChanged() => SlidesChanged?.Invoke();
    /// <summary>True for a media item whose file is not in the library now.</summary>
    public bool IsMissing => Kind == ItemKind.Media && Slides.FirstOrDefault()?.Media is not { IsMissing: false };
    public List<Slide> Slides { get; init; } = [];
    public bool IsSong => Kind == ItemKind.Song;
    /// <summary>True when the item plays a file that is not there. A cue still runs its other actions.</summary>
    public bool HasMissingFile => IsMissing || Kind == ItemKind.Cue && CueSteps.Any(s => SourceCatalog.Find(s.Source) is not { Missing: false });
    internal IEnumerable<CueStep> CueSteps => Slides.SelectMany(s => s.Actions.Steps).OfType<CueStep>();
    /// <summary>What a cue plays that has a picture, for its card: the first such file.</summary>
    internal LayerCue? CuePicture => Kind != ItemKind.Cue ? null : CueSteps.Select(s => SourceCatalog.Find(s.Source)).FirstOrDefault(e => e is { Missing: false, Layer: not "audio" })?.Cue;
    /// <summary>False for a media item and a cue: the editors of words do not open them.</summary>
    public bool HasWords => Kind is not (ItemKind.Media or ItemKind.Cue);
    /// <summary>The passage behind a scripture item; null for other items.</summary>
    public ScriptureSource? Scripture { get; set; }
    /// <summary>Who wrote the song and who has the rights; null when nobody typed it in.</summary>
    [SkipEmpty] public SongInfo? Info { get; set => Set(ref field, value); }
    /// <summary>The versions of one song have the same value here; null for a song that has one version. See <see cref="SongVersions"/>.</summary>
    public Guid? Song { get; set { if (Set(ref field, value)) VersionsChanged(); } }
    /// <summary>A name for this version, beside its folder: "Alternate". Empty when the folder says enough.</summary>
    [SkipEmpty] public string VersionName { get; set => Set(ref field, value ?? ""); } = "";
    Destination _destination;
    /// <summary>
    /// The layer of its slides. Announcements have a layer above the slides and a live slide of their own, so a loop in the lobby goes
    /// on while the songs change. A media item has no words, so this changes nothing there.
    /// </summary>
    public Destination Destination { get => _destination; set { if (Set(ref _destination, value)) RaisePlace(); } }
    string _ownLayer = "";
    /// <summary>The key of the layer of the user that shows the slides. It counts only for <see cref="Destination.Own"/>. While there is no such layer, the slides show on the slide layer.</summary>
    [SkipEmpty] public string OwnLayer { get => _ownLayer; set { if (Set(ref _ownLayer, value)) RaisePlace(); } }
    [JsonIgnore] public bool IsAnnouncements => Destination == Destination.Announcements && HasWords;
    /// <summary>The layer of its slides when that is not the slide layer, for the outline and the header; else null.</summary>
    public Layer? OtherLayer => HasWords && Destination != Destination.Slide && LiveState.Current.LayerOf(this) is { Kind: not LayerKind.Slide } layer ? layer : null;
    public bool IsElsewhere => OtherLayer is not null;
    public string PlaceGlyph => OtherLayer?.Glyph ?? "";
    public string PlaceTip => OtherLayer is not { } l ? "" : l.Kind == LayerKind.Stage ? "Shows on the stage screens only" : $"Shows on the layer {l.Name}";
    internal void RaisePlace() { foreach (var name in new[] { nameof(IsAnnouncements), nameof(IsElsewhere), nameof(PlaceGlyph), nameof(PlaceTip), nameof(SpokenName) }) Raise(name); }
    double _textScale = 1;
    /// <summary>
    /// The item's text size against its theme, from the item menu. ProPresenter's Text button formats selected slides;
    /// one size per item keeps a song or passage consistent from slide to slide.
    /// </summary>
    public double TextScale { get => _textScale; set { if (Set(ref _textScale, value)) Raise(nameof(ThumbFontSize)); } }
    public double ThumbFontSize => 15 * TextScale;
    /// <summary>
    /// What the operator checks before going live, for the outline: a song's arrangement, a media item's length or "Missing".
    /// Slide and verse counts are left out; the run header gives them.
    /// </summary>
    public string OutlineDetail => Kind switch { ItemKind.Song => Arrangement, ItemKind.Media => Detail, _ => IsToDo ? "To do" : "" };
    /// <summary>What a screen reader says for its row in the outline: all that the row shows with icons and small text.</summary>
    /// <summary>The version of a song that has more than one; else empty.</summary>
    public string VersionLabel => SongVersions.LabelOf(this);
    /// <summary>Another version of the song came or went, or has another name.</summary>
    internal void VersionsChanged() { Raise(nameof(VersionLabel)); Raise(nameof(SpokenName)); }
    public string SpokenName => string.Join(", ", new[] { Title, VersionLabel, OutlineDetail, HasMissingFile && !IsMissing ? "a file is missing" : "", PlaceTip, IsLive ? "on screen" : "" }.Where(t => t.Length > 0));
    bool _live;
    /// <summary>True for an item that holds a live slide. The outline shows it as the selected row.</summary>
    [JsonIgnore] public bool IsLive { get => _live; set { if (Set(ref _live, value)) Raise(nameof(SpokenName)); } }

    /// <summary>The arrangement that the library marks for this song, else the one named "Default", else the first one.</summary>
    internal SongArrangement? MarkedArrangement =>
        Arrangements.FirstOrDefault(a => a.Id == DefaultArrangement) ?? Arrangements.FirstOrDefault(a => a.Name == "Default") ?? Arrangements.FirstOrDefault();

    /// <summary>Goes back to the library's arrangement, for an item that is in no service.</summary>
    public void UseDefaultArrangement() { if (MarkedArrangement is { } marked) Arrangement = marked.Name; }

    /// <summary>
    /// Takes the content of another copy of the same presentation. Ensures: a slide or an arrangement that both have stays the
    /// same object here, so a live slide stays live; the section and the arrangement that plays stay as they are.
    /// </summary>
    public void CopyFrom(ServiceItem other)
    {
        Title = other.Title; Detail = other._detail; IsToDo = other.IsToDo; Size = other.Size; Theme = other.Theme; TextScale = other.TextScale; Transition = other.Transition; Seconds = other.Seconds; Loops = other.Loops; Destination = other.Destination; OwnLayer = other.OwnLayer;
        Scripture = other.Scripture; Info = other.Info; Song = other.Song; VersionName = other.VersionName; DefaultArrangement = other.DefaultArrangement; KnownGroups = other.KnownGroups;
        var mine = Slides.ToDictionary(s => s.Id);
        var next = other.Slides.ToList();
        for (int i = 0; i < next.Count; i++)
        {
            if (mine.TryGetValue(next[i].Id, out var known)) { known.CopyFrom(next[i]); next[i] = known; }
            next[i].Item = this;
            next[i].Number = i + 1;
        }
        Slides.Clear();
        Slides.AddRange(next);
        var playing = Arrangements.FirstOrDefault(a => a.Name == Arrangement)?.Id;
        var lists = Arrangements.ToDictionary(a => a.Id);
        var order = other.Arrangements.ToList();
        Arrangements.Clear();
        foreach (var a in order)
        {
            var keep = a;
            if (lists.TryGetValue(a.Id, out var known))
            {
                keep = known;
                known.Name = a.Name;
                if (!known.Order.SequenceEqual(a.Order)) { known.Order.Clear(); foreach (var g in a.Order) known.Order.Add(g); }
            }
            Arrangements.Add(keep);
        }
        if (Arrangements.FirstOrDefault(a => a.Id == playing) is { } still) Arrangement = still.Name; else UseDefaultArrangement();
        RaiseSlidesChanged();
    }

    /// <summary>
    /// The key that jumps to each group, as ProPresenter's group hotkeys do. A group of the library that has a key of its own
    /// keeps it. Of the others, a numbered group takes its number (Verse 2 is 2); any other takes the first letter of its name that the item has not used (Chorus is C,
    /// then Coda is O). A key that takes a slide goes to that slide, so a group has it only when the slide is the first of the group.
    /// Ensures: each key belongs to one group of this item; a group with no free key has none.
    /// </summary>
    public IReadOnlyDictionary<string, char> GroupKeys()
    {
        var map = new Dictionary<string, char>();
        var used = new HashSet<char>();
        var groups = Slides.Select(s => s.Group).Distinct().ToList();
        var keyed = Slides.Where(s => s.KeyText.Length > 0).ToList();
        bool Take(char key, string group) => keyed.All(s => s.KeyText[0] != key || s.Group == group && Slides.First(x => x.Group == group) == s) && used.Add(key);
        foreach (var group in groups)
            if (GroupCatalog.Find(group)?.Shortcut is [var own] && Take(own, group)) map[group] = own;
        foreach (var group in groups.Where(g => !map.ContainsKey(g)))
        {
            char last = group.Length > 0 ? group[^1] : ' ';
            if (char.IsAsciiDigit(last) && (group.Length == 1 || !char.IsAsciiDigit(group[^2])) && Take(last, group)) { map[group] = last; continue; }
            foreach (var ch in group.ToUpperInvariant())
                if (ch is >= 'A' and <= 'Z' && Take(ch, group)) { map[group] = ch; break; }
        }
        return map;
    }

    /// <summary>The group a key jumps to in this item, or null.</summary>
    public string? GroupForKey(char key) => GroupKeys().FirstOrDefault(kv => kv.Value == key).Key;
}

public sealed class ServiceSection : List<ServiceItem>
{
    public ServiceSection(string name, List<ServiceItem> items) : base(items) => Name = name;
    public string Name { get; set; }
    /// <summary>The color of the header, or null for a plain one.</summary>
    public Color? Color { get; set; }
    /// <summary>The same for a binding: transparent for a plain header.</summary>
    public Color Tint => Color ?? default;
    /// <summary>A screen reader takes the name of a group from here.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// What one media-type layer (media, announcements, audio) plays. A new cue on a layer replaces the one before it.
/// Picture is a still for the output (see <see cref="Controls.Pictures"/>); without one the output draws the two tint colors.
/// </summary>
public sealed record LayerCue(string Title, MediaKind Kind, double Duration = 0, EndAction AtEnd = EndAction.Hold, string Picture = "", Color? TintA = null, Color? TintB = null)
{
    /// <summary>The name of the bin item it came from, so that a rename of the item reaches a cue that is playing.</summary>
    public string Source { get; init; } = "";
    /// <summary>How the picture sits on the screen: Fill crops it, Fit leaves bars, Stretch changes its shape.</summary>
    public string Scale { get; init; } = "Fill";
    /// <summary>It takes the words off the screens as it comes on, unless a slide brought it.</summary>
    public bool Foreground { get; init; }
    /// <summary>How it comes on; null for the transition of all media. A cue that a slide of the service brought has the transition of that slide.</summary>
    public Transition? Transition { get; init; }

    /// <summary>"m:ss" to seconds; empty for an image or a live input.</summary>
    public static double Seconds(string length)
    {
        var parts = length.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out var m) && int.TryParse(parts[1], out var sec) ? m * 60 + sec : 0;
    }

    /// <summary>The cue for a slide's media action. Video and images go to the media layer; audio to the audio layer.</summary>
    public static (string Layer, LayerCue Cue) From(SlideMedia m) =>
        SourceCatalog.Find(m.Name) is { } e ? (e.Layer, e.Cue) : (m.Kind == MediaKind.Audio ? "audio" : "media", new LayerCue(m.Name, m.Kind));
}

/// <summary>The play state of one timed layer (media, announcements, audio, a custom video box), driven by the player of the Show page.</summary>
public sealed class TransportSource : Observable
{
    public string LayerKey { get; init; } = "";
    public string Name { get; set; } = "";
    public string Glyph { get; set; } = "";
    /// <summary>Rises with every new cue, so the player of the Show page can have the last ones.</summary>
    public int CueOrder { get; set; }
    string _title = "";
    public string Title { get => _title; set => Set(ref _title, value); }
    double _duration;
    public double Duration { get => _duration; set => Set(ref _duration, value); }
    double _pos;
    /// <summary>Seconds from the start of what plays. To set it is to jump there.</summary>
    public double Position { get => _pos; set { if (Set(ref _pos, value)) { Raise(nameof(TimeText)); Sought?.Invoke(this); } } }
    /// <summary>Raised when somebody jumped to another position, and not when the time only went on.</summary>
    public event Action<TransportSource>? Sought;
    /// <summary>The time went on to here.</summary>
    internal void GoOn(double position) { if (Set(ref _pos, position, nameof(Position))) Raise(nameof(TimeText)); }
    bool _playing;
    /// <summary>A start at the end begins again from the start.</summary>
    public bool IsPlaying { get => _playing; set { if (value && !_playing && Duration > 0 && Position >= Duration) Position = 0; Set(ref _playing, value); } }
    EndAction _atEnd;
    /// <summary>What happens at the end of this cue. It starts as the choice of the item, and the operator can change it while it plays.</summary>
    public EndAction AtEnd { get => _atEnd; set { if (Set(ref _atEnd, value)) Raise(nameof(IsLooping)); } }
    public bool IsLooping => AtEnd == EndAction.Loop;
    public string TimeText => $"{Fmt(Position)} / {Fmt(Duration)}";
    static string Fmt(double s) => $"{(int)s / 60}:{(int)s % 60:00}";
}

/// <summary>
/// All live state for the prototype. Views read it and send intents through its methods;
/// nothing else changes output.
/// </summary>
public sealed partial class LiveState : Observable
{
    public static LiveState Current { get; } = new();

    public ObservableCollection<Layer> Layers { get; } = [];
    /// <summary>The operator's clear groups, which are in the menu of Clear all. Clear all itself is fixed.</summary>
    public ObservableCollection<ClearGroup> ClearGroups { get; } = [];
    /// <summary>Raised after any edit to the clear groups, so an open editor shows it.</summary>
    public event Action? ClearGroupsChanged;
    public void NotifyClearGroups() => ClearGroupsChanged?.Invoke();

    /// <summary>Changes the clear groups as a step that Undo takes back.</summary>
    public void EditClearGroups(string name, Action redo, Action undo) => UndoStack.Edit.Do(name, () => { redo(); NotifyClearGroups(); }, () => { undo(); NotifyClearGroups(); });

    /// <summary>Adds an empty clear group with a free name.</summary>
    public ClearGroup AddClearGroup()
    {
        var g = Data.ClearGroups.Create(this);
        EditClearGroups("New clear group", () => { if (!ClearGroups.Contains(g)) ClearGroups.Add(g); }, () => ClearGroups.Remove(g));
        return g;
    }

    /// <summary>Renames a clear group. Two groups never have one name, because a step finds a group by its name.</summary>
    public void RenameClearGroup(ClearGroup g, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == g.Name) return;
        var was = g.Name;
        name = Library.FreeName(name, ClearGroups.Where(x => x != g).Select(x => x.Name));
        EditClearGroups($"Rename {was}", () => { g.Name = name; ContentNames.Sync(); }, () => { g.Name = was; ContentNames.Sync(); });
    }

    /// <summary>Removes a clear group. Ctrl+Z puts it back in its place.</summary>
    public void RemoveClearGroup(ClearGroup g)
    {
        int at = ClearGroups.IndexOf(g);
        if (at < 0) return;
        ClearGroups.RemoveAt(at);
        NotifyClearGroups();
        Trash.Push("cleargroups", $"clear group {g.Name}", () =>
        {
            if (ClearGroups.Contains(g)) return;
            g.Name = Library.FreeName(g.Name, ClearGroups.Select(x => x.Name));
            foreach (var k in g.Keys.Where(k => Layers.All(l => l.Key != k)).ToList()) g.Keys.Remove(k);
            ClearGroups.Insert(Trash.At(at, ClearGroups.Count), g);
            NotifyClearGroups();
        }, g.Id);
    }
    public ObservableCollection<Screen> Screens { get; } = [];
    /// <summary>Every slide of the service, item after item. Next on an item's last slide takes the next item's first.</summary>
    /// <summary>The slides the show plays, in order. A song follows its arrangement, so a slide can be here more than once: use the index, not IndexOf.</summary>
    public List<Slide> Slides { get; } = [];
    public List<ServiceSection> Service { get; } = [];
    public IEnumerable<ServiceItem> Items => Service.SelectMany(s => s);
    public List<TransportSource> Transport { get; } = [];
    public string ServiceName => Plans.All.FirstOrDefault(p => p.IsCurrent)?.Name ?? "";

    /// <summary>Raised after any change that alters what an output shows.</summary>
    public event Action? OutputChanged;
    /// <summary>Raised after the running order changes (item added or removed).</summary>
    public event Action? ServiceChanged;

    Screen? _preview;
    public Screen PreviewScreen { get => _preview!; set { if (Set(ref _preview, value)) RaiseOutput(); } }

    // ---- Output groups ----
    // Each screen's switch is the one store: a group is on while any of its screens is on, and switching a group
    // switches every screen in it. Settings › Screens, macros and the title bar all write through SetGroup.
    public bool AudienceOn { get => IsGroupOn(ScreenGroup.Audience); set => SetGroup(ScreenGroup.Audience, value); }
    public bool StageOn { get => IsGroupOn(ScreenGroup.Stage); set => SetGroup(ScreenGroup.Stage, value); }
    public bool IsGroupOn(ScreenGroup g) => ScreensIn(g).Any(s => s.IsEnabled);
    public void SetGroup(ScreenGroup g, bool on)
    {
        bool changed = false;
        foreach (var s in ScreensIn(g)) if (s.IsEnabled != on) { s.IsEnabled = on; changed = true; }
        if (changed) RaiseOutput();
    }
    public IEnumerable<Screen> ScreensIn(ScreenGroup g) => Screens.Where(s => s.Group == g);

    /// <summary>A screen sends while its own switch is on.</summary>
    public bool IsSending(Screen s) => s.IsEnabled;

    /// <summary>Why a screen shows nothing, or null when it sends.</summary>
    public string? OffReason(Screen s) =>
        !IsGroupOn(s.Group) ? $"{s.Group} output is off" : !s.IsEnabled ? $"{s.Name} is turned off" : null;

    public string GroupSummary(ScreenGroup g)
    {
        var all = ScreensIn(g).ToList();
        int on = all.Count(s => s.IsEnabled);
        return all.Count == 0 ? "No screens" : $"{on} of {all.Count} screen{(all.Count == 1 ? "" : "s")} on";
    }

    /// <summary>All: the group and every screen in it send. Some: only part of it. Off: nothing in the group sends.</summary>
    public GroupPower PowerOf(ScreenGroup g)
    {
        var all = ScreensIn(g).ToList();
        int on = all.Count(s => s.IsEnabled);
        return on == 0 ? GroupPower.Off : on == all.Count ? GroupPower.All : GroupPower.Some;
    }

    /// <summary>
    /// The title bar toggle: on turns every screen in the group on, off turns every one off. ProPresenter skips NDI
    /// and SDI screens here; this switches virtual screens too, so one click means every screen in the group.
    /// Ensures: PowerOf(g) is All when on is true and the group has screens, else Off.
    /// </summary>
    public void SetGroupPower(ScreenGroup g, bool on)
    {
        SetGroup(g, on);
        Log($"{g}: every screen {(on ? "on" : "off")}");
        Commit($"{g}: every screen {(on ? "on" : "off")}", g == ScreenGroup.Audience ? "\uE7F4" : "\uE7F8");
        RaiseOutput();
    }

    // ---- Looks ----
    /// <summary>The look whose layer sets every audience screen shows now, or null when the screens match none.</summary>
    public LookPreset? LiveLook
    {
        get
        {
            var audience = ScreensIn(ScreenGroup.Audience).ToList();
            var live = LookPresets.All.Where(p => p.IsLive(audience)).ToList();
            // Two looks can hold the same layer sets; the one switched or saved last keeps the name.
            return live.FirstOrDefault(p => p.Name == _lastLook) ?? live.FirstOrDefault();
        }
    }
    string? _lastLook;
    public string LiveLookName => LiveLook?.Name ?? "Custom";

    /// <summary>Switches every audience screen the look names in one step. Returns false when no look has that name.</summary>
    public bool ApplyLook(string name)
    {
        if (LookPresets.Find(name) is not { } look) return false;
        var was = LiveLookName;
        foreach (var s in ScreensIn(ScreenGroup.Audience))
            if (look.Layers.TryGetValue(s.Key, out var set)) s.Look = set;
        _lastLook = look.Name;
        Log($"Look {look.Name}");
        Commit($"Look: {look.Name}", "\uE890");
        RaiseOutput();
        if (was != look.Name) FireLater(TriggerKind.LookLive, look.Name, $"look {look.Name} went live");
        return true;
    }

    /// <summary>Changes the layer sets that a look gives these screens, by key; null leaves a screen as it is. The live look changes the screens at once.</summary>
    public void SetLookLayers(LookPreset look, IReadOnlyDictionary<string, string?> sets)
    {
        bool live = LiveLook == look;
        foreach (var (screen, set) in sets)
            if (set is null) look.Layers.Remove(screen); else look.Layers[screen] = set;
        if (live) ApplyLook(look.Name); else RaiseOutput();
    }

    /// <summary>Saves the audience screens' layer sets as a look. A look of the same name is replaced.</summary>
    public LookPreset SaveLook(string name)
    {
        name = name.Trim();
        var layers = ScreensIn(ScreenGroup.Audience).ToDictionary(s => s.Key, s => s.Look);
        _lastLook = name;
        if (LookPresets.Find(name) is { } old) { old.Layers.Clear(); foreach (var (k, v) in layers) old.Layers[k] = v; RaiseOutput(); return old; }
        var look = new LookPreset(name, "Saved from the screens", layers);
        LookPresets.All.Add(look);
        RaiseOutput();
        return look;
    }

    // ---- Slides ----
    /// <summary>Where a live slide stood: the slide, how many times it had already played in its item, and its place in the item.</summary>
    internal sealed record LivePlace(Slide Slide, int Nth, int At);

    /// <summary>What to find the slide at a place again by, when the running order is another one; null for no slide.</summary>
    LivePlace? PlaceAt(int index)
    {
        if (SlideAt(index) is not { } slide) return null;
        int start = index;
        while (start > 0 && Slides[start - 1].Item == slide.Item) start--;
        return new(slide, Slides.GetRange(start, index - start).Count(s => s == slide), index - start);
    }

    /// <summary>The present index of a slide that stood at this index once; -1 when the show does not play it any more.</summary>
    internal int IndexOf(LivePlace stood, int index)
    {
        if (SlideAt(index) == stood.Slide) return index;
        var at = Enumerable.Range(0, Slides.Count).Where(i => Slides[i] == stood.Slide).ToList();
        return at.Count == 0 ? -1 : at[Math.Min(stood.Nth, at.Count - 1)];
    }

    /// <summary>The live slide of one layer.</summary>
    sealed class LiveSpot(string layer)
    {
        public string Layer { get; } = layer;
        /// <summary>The place in the show, or -1.</summary>
        public int Index = -1;
        /// <summary>A live slide that an edit or another arrangement removed. An undo can bring it back, and then it goes on screen again.</summary>
        public LivePlace? Wanted;
        /// <summary>The items that came after the live one when it left the service. The show goes on with the first of them that is still there.</summary>
        public IReadOnlyList<ServiceItem>? After;
        /// <summary>
        /// The slide on the screens when it is not the one at the place: it is from the service that was open before, or the place is a
        /// media card with no file, which cannot replace it. It stays up until the next slide is taken.
        /// </summary>
        public Slide? Carried;
        /// <summary>The seconds until the next slide comes by itself; null while nothing counts. See <see cref="AdvanceTick"/>.</summary>
        public int? Left;
        /// <summary>The presentation that the operator paused.</summary>
        public ServiceItem? Held;
        /// <summary>The clicks of its builds that the slide had, and when the last one was, on the clock of <see cref="Controls.Rendering.FrameClock"/>. See LiveState.Builds.cs.</summary>
        public int Step;
        public double StepAt = LongAgo;
        /// <summary>The clicks that the slide needed then. After an edit that changes it, all of the slide shows, so an edit takes nothing off the screens.</summary>
        public int Steps;
        /// <param name="keeps">It is the same slide at another place, so its builds go on.</param>
        public void Set(int index, Slide? carried = null, bool keeps = false)
        {
            (Index, Carried, Wanted, Left, After) = (index, carried, null, null, null);
            if (!keeps) (Step, StepAt, Steps) = (0, LongAgo, 0);
        }
    }
    readonly LiveSpot _words = new("slide"), _announced = new("ann"), _staged = new("stage");
    /// <summary>The live slides of the layers that the user added.</summary>
    readonly Dictionary<string, LiveSpot> _own = [];
    /// <summary>The last cue. It has no layer of its own, so the words of the slide before it stay up.</summary>
    readonly LiveSpot _cued = new("");
    List<LiveSpot> Spots => [.. SlideSpots, _cued];
    IEnumerable<LiveSpot> SlideSpots => Layers.Where(l => l.TakesSlides).Select(l => SpotOf(l.Key));
    /// <summary>The layer of the last slide with a layer. A step out of another layer than the slide layer ends what is there, also when a cue came between.</summary>
    LiveSpot _layered;
    /// <summary>The one that the operator took last. Next and Previous go on from there.</summary>
    LiveSpot _place;
    LiveSpot SpotOf(ServiceItem item) => item.Kind == ItemKind.Cue ? _cued : SpotOf(LayerOf(item).Key);
    LiveSpot SpotOf(string layer) => layer switch { "slide" => _words, "ann" => _announced, "stage" => _staged, _ => _own.TryGetValue(layer, out var spot) ? spot : _own[layer] = new(layer) };
    Slide? On(LiveSpot spot) => spot.Carried ?? SlideAt(spot.Index);

    /// <summary>The place of the slide that the operator took last, on any layer.</summary>
    public int TakenIndex => _place.Index;
    public Slide? TakenSlide => On(_place);
    public ServiceItem? TakenItem => TakenSlide?.Item;
    public int LiveSlideIndex => _words.Index;
    /// <summary>The slide of the slide layer. The stage screens follow it, but for a slide that is only for them.</summary>
    public Slide? LiveSlide => On(_words);
    /// <summary>The slide of the announcements layer.</summary>
    public Slide? Announcement => On(_announced);
    public ServiceItem? LiveItem => LiveSlide?.Item;

    /// <summary>True for a place in the show that the operator sees as live.</summary>
    public bool IsLiveAt(int index) => Spots.Any(spot => spot.Index == index && SlideAt(index) is { } slide && Shows(spot, slide));

    /// <summary>True for the place that Next and Previous go on from, while it is not live: after a clear, on a cue, or on a media card with no file.</summary>
    public bool IsPlaceAt(int index) => _place.Index == index && !IsLiveAt(index);

    /// <summary>The words of a slide show while its layer is on. A media card has no words: it is live while its media plays or shows.</summary>
    bool Shows(LiveSpot spot, Slide slide) => spot == _staged ? L("stage").IsOn : spot != _cued && !slide.IsMedia && L(spot.Layer).IsOn || slide.IsMedia && new[] { "media", "audio" }.Any(k => L(k).IsOn && Brings(slide, k));

    /// <summary>The slide's number in its item as the show plays it. Requires: index is in Slides, or -1 for the slide that was taken last.</summary>
    public int NumberOf(int index) => index < 0 ? _place.Carried?.Number ?? 0 : index - FirstOf(Slides[index].Item) + 1;

    /// <summary>
    /// True for the first slide each time the show plays a group, also when the same group plays twice in a row.
    /// Requires: index is in Slides.
    /// </summary>
    public bool StartsGroup(int index)
    {
        var s = Slides[index];
        return index == 0 || Slides[index - 1].Item != s.Item || Slides[index - 1].Group != s.Group
            || s.Item.IsSong && s.Item.Slides.First(x => x.Group == s.Group) == s;
    }

    /// <summary>Takes the first slide that the show plays of an item.</summary>
    public void TakeItem(ServiceItem item) => TakeSlide(FirstOf(item));

    int FirstOf(ServiceItem item) => Slides.FindIndex(s => s.Item == item);

    readonly HashSet<string> _dimmed = [];
    object? _dimOwner;
    /// <summary>True while a clear button under the pointer or focus would clear this layer; the preview fades it.</summary>
    public bool IsDimmed(string key) => _dimmed.Contains(key);

    /// <summary>
    /// A clear button is under the pointer or has keyboard focus: fade, in the preview, what a click on it would clear.
    /// The owner is the button, so leaving one button never undoes the dim the next button has already set.
    /// </summary>
    public void Dim(object owner, IEnumerable<string> keys)
    {
        _dimOwner = owner;
        var next = keys.Where(k => Layers.Any(l => l.Key == k && l.IsOn && l.IsVisual)).ToHashSet();
        if (_dimmed.SetEquals(next)) return;
        _dimmed.Clear();
        _dimmed.UnionWith(next);
        RaiseOutput();
    }

    public void Undim(object owner)
    {
        if (_dimOwner != owner) return;
        _dimOwner = null;
        if (_dimmed.Count == 0) return;
        _dimmed.Clear();
        RaiseOutput();
    }

    /// <summary>The keys a skip-locked clear (Clear all, a clear group) would remove now.</summary>
    public IEnumerable<string> WouldClear(Func<Layer, bool> which) => Layers.Where(l => which(l) && l.IsOn && !l.IsLocked).Select(l => l.Key);

    string _scenario = "Sunday worship";
    public string Scenario { get => _scenario; private set => Set(ref _scenario, value); }

    List<string>? _lastClear;
    /// <summary>The message that the last clear took off, so that its undo gives it back with its timer and its time to hide.</summary>
    ShowMessage? _clearedMessage;
    public bool CanUndo => _lastClear is { Count: > 0 };

    public Layer L(string key) => Layers.First(l => l.Key == key);

    // ---- Layer cues ----
    readonly Dictionary<string, LayerCue> _cues = [];

    /// <summary>What a media-type layer plays, or null. The cue stays after a clear, so Undo brings it back.</summary>
    public LayerCue? CueOn(string key) => _cues.GetValueOrDefault(key);

    /// <summary>The layer that took the last cue. The transport card switches to it.</summary>
    public string? LastCued { get; private set; }
    /// <summary>Counts cues, so a view can tell a new cue from a repaint.</summary>
    public int CueCount { get; private set; }

    /// <summary>
    /// Puts a cue on a media-type layer and replaces what was on it, as ProPresenter does: one layer, one source.
    /// The same file already on air keeps playing from where it is, so retaking a slide does not restart its loop. One that is
    /// over starts again, but not behind a slide with words: the next verse with the same background keeps the last picture.
    /// Raises no event; callers raise OutputChanged once after all their layer changes.
    /// </summary>
    bool PutCue(string key, LayerCue cue)
    {
        if (_bringer is { } slide) cue = cue with { Transition = TransitionSettings.For(slide, cue) };
        var layer = L(key);
        if (layer.IsLocked && !(layer.IsOn && _cues.TryGetValue(key, out var kept) && kept.Title == cue.Title))
        {
            layer.Held = cue;
            Skip($"{layer.Name} is locked: held {cue.Title}");
            return false;
        }
        bool same = layer.IsOn && _cues.TryGetValue(key, out var old) && old.Title == cue.Title && !(_bringer is null or { IsMedia: true } && IsOver(key));
        _cues[key] = cue;
        layer.Content = cue.Title;
        layer.IsOn = true;
        _lastClear?.Remove(key); // Undo must not bring back what this cue replaced.
        // A retake of the file already on air is not a new cue: it keeps its place and does not pull the transport.
        if (!same && !_dry) TrackCue(key, cue);
        MakeRoom(key, cue);
        return true;
    }

    /// <summary>The slide that goes live now, while its media and its actions run. What they put on a layer comes with its transition.</summary>
    Slide? _bringer;

    int _cueOrder;

    /// <summary>
    /// The one place a new source on a layer starts its transport: bins, slides, macros, Set layer and history restores
    /// all come here. Makes a transport for a custom video layer the first time it plays a timed file.
    /// </summary>
    void TrackCue(string key, LayerCue cue)
    {
        var layer = L(key);
        var t = Transport.FirstOrDefault(t => t.LayerKey == key);
        if (t is null)
        {
            if (cue.Duration <= 0) return;
            t = new TransportSource { LayerKey = key };
            Transport.Add(t);
        }
        t.Name = layer.Name;
        t.Glyph = layer.Glyph;
        t.Title = cue.Title;
        t.Duration = cue.Duration;
        t.AtEnd = cue.AtEnd;
        t.CueOrder = ++_cueOrder;
        t.GoOn(0);
        t.IsPlaying = cue.Duration > 0;
        LastCued = key;
        CueCount++;
    }

    /// <summary>Cues a source from a bin or a macro on its layer, replacing what played there.</summary>
    /// <param name="ready">Shows the first picture and waits for Play. The same item already on air goes on.</param>
    public void Cue(string key, LayerCue cue, bool ready = false)
    {
        int cues = CueCount;
        bool put = PutCue(key, cue);
        if (ready && CueCount != cues && Transport.FirstOrDefault(t => t.LayerKey == key) is { } t) t.IsPlaying = false;
        if (put) Commit($"{L(key).Name}: {cue.Title}", key == "audio" ? "\uEC4F" : "\uE714");
        Raise(nameof(CanUndo));
        RaiseOutput();
    }
    public void NotifyOutput() => RaiseOutput();
    /// <summary>True while a layer shows or plays something.</summary>
    public bool IsAnythingOn => Layers.Any(l => l.IsOn);

    LiveState() => _place = _layered = _words;

    /// <summary>Clears the named layers, locked or not: the operator asked for exactly these.</summary>
    public void Clear(params string[] keys) => ClearCore(keys, skipLocked: false);

    /// <summary>
    /// Clear all, and every macro clear, skip locked layers. That is what a lock is for. Clear all by hand also stops the macros that run,
    /// because their next step would put something on the empty screens.
    /// </summary>
    public void ClearAll() => ClearAll(andLocked: false);

    /// <param name="andLocked">The operator asked for the locked layers too.</param>
    public void ClearAll(bool andLocked)
    {
        if (_inMacro == 0) foreach (var r in _runs.ToList()) StopMacro(r.M);
        ClearCore(Layers.Select(l => l.Key).ToArray(), skipLocked: !andLocked);
    }

    /// <summary>A clear group from the Clear all menu: the layers of the given kinds, skipping locked ones as Clear all does.</summary>
    public void ClearKinds(Func<Layer, bool> which) => ClearCore(Layers.Where(which).Select(l => l.Key).ToArray(), skipLocked: true);

    /// <summary>A clear group's button: its layers, skipping locked ones as Clear all does.</summary>
    public void ClearGroupLayers(ClearGroup g) => ClearKinds(l => g.Keys.Contains(l.Key));

    void ClearCore(string[] keys, bool skipLocked)
    {
        var cleared = keys.Where(k => Layers.FirstOrDefault(l => l.Key == k) is { IsOn: true } l && !(skipLocked && l.IsLocked)).ToList();
        if (cleared.Count == 0) return;
        // A clear by hand is quick, even after a macro faded that layer slowly.
        foreach (var k in cleared) { if (_inMacro == 0) L(k).FadeSeconds = 0; L(k).IsOn = false; }
        if (cleared.Contains("msg")) { _clearedMessage = Messages.FirstOrDefault(m => m.IsShowing); foreach (var m in Messages) m.IsShowing = false; }
        _lastClear = cleared;
        LastClearTime = DateTime.Now;
        _dimmed.Clear();
        Raise(nameof(CanUndo));
        Commit(cleared.Count == 1 ? $"Cleared {L(cleared[0]).Name}" : $"Cleared {string.Join(", ", cleared.Select(k => L(k).Name))}", "\uE894");
        RaiseOutput();
    }

    /// <summary>When the last clear happened, so Ctrl+Z can tell whether a clear or a delete came last.</summary>
    public DateTime LastClearTime { get; private set; }

    /// <summary>
    /// Ctrl+Z on every page: takes back the newest of the edits, the deletes and the last clear. A clear comes back only while it is the
    /// last thing that was done: someone who takes back edits one after the other must not put old content on the screens.
    /// The Undo button of the clear panel has no such limit.
    /// </summary>
    public void UndoLast()
    {
        var steps = UndoStack.Edit;
        steps.Settle();
        var deleted = Trash.Latest;
        if (IsClearLast) Undo();
        else if (IsEditLast)
        {
            var name = steps.UndoName;
            steps.Undo();
            Announce($"Undid: {name}");
        }
        else if (deleted is not null) Trash.Undo();
        else Announce("Nothing to undo");
    }

    bool IsClearLast => CanUndo && LastClearTime > UndoStack.Edit.LastTime && LastClearTime > Trash.LastTime;
    bool IsEditLast => UndoStack.Edit.CanUndo && UndoStack.Edit.UndoTime > (Trash.Latest?.Time ?? default);

    /// <summary>What <see cref="UndoLast"/> would take back now. It is equal to an older one only while that is the same thing.</summary>
    internal object UndoMark => IsClearLast ? ("clear", LastClearTime) : IsEditLast ? ("edit", UndoStack.Edit.UndoTime) : ("delete", Trash.Latest?.Time ?? default);

    /// <summary>Ctrl+Y on every page: does the last edit again that Ctrl+Z took back.</summary>
    public void RedoLast()
    {
        var steps = UndoStack.Edit;
        steps.Settle();
        if (!steps.CanRedo) return;
        var name = steps.RedoName;
        steps.Redo();
        Announce($"Did again: {name}");
    }

    public void Undo()
    {
        if (_lastClear is null) return;
        // A layer can be gone since the clear.
        foreach (var k in _lastClear) if (Layers.FirstOrDefault(l => l.Key == k) is { } layer) layer.IsOn = true;
        if (_lastClear.Contains("msg") && _clearedMessage is { } m && Messages.Contains(m)) m.IsShowing = true;
        _lastClear = null;
        MarkLiveItem();
        Raise(nameof(CanUndo));
        Commit("Undid the clear", "\uE7A7");
        RaiseOutput();
    }

    /// <summary>
    /// Takes a slide of the service live, layer by layer as ProPresenter does:
    /// the slide's words replace the layer that its presentation goes to, which is the slide layer when the user chose no other one, and its media action replaces what plays on that action's layer
    /// (video and images on media, audio on audio). Layers the slide has nothing for keep playing, so a text slide
    /// leaves the background loop running, and a slide of one layer leaves the slide of the other one. A media card has no words: it empties
    /// its layer. The picture of a slide on another layer is below the slide layer, so the words there go too, unless a screen shows them
    /// without that layer, or the layer has only a part of the screen.
    /// A slide for the stage plays no media, so the room sees and hears no change. It ends with the next slide that the operator takes.
    /// A missing file cannot replace anything: a missing media card leaves every layer as it was (the words stay up)
    /// and only moves the live position, so Next carries on past it.
    /// </summary>
    /// <param name="step">True for Next and Previous. A step out of the announcements, or of a layer of the user, ends what is there, or it would cover what comes next.</param>
    public void TakeSlide(int index, bool step = false) => Take(index, step, byClock: false);

    /// <param name="built">The slide comes with all of its builds done, because the operator goes back to it.</param>
    /// <param name="byClock">
    /// The slide comes by itself. The operator can be somewhere else in the service, so the place that Next goes on from stays, and a
    /// loop of announcements does not take the media or the words of what the operator shows.
    /// </param>
    void Take(int index, bool step, bool byClock, bool built = false)
    {
        if (index < 0 || index >= Slides.Count) return;
        CameByClock = byClock;
        var s = Slides[index];
        var spot = SpotOf(s.Item);
        if (s.Item.IsToDo) { Note($"{s.Item.Title} is still to do, so nothing changed"); return; }
        if (spot == _cued) { TakeCue(index, s); return; }
        var layer = L(spot.Layer);
        var before = On(spot);
        var previousItem = before?.Item;
        bool missing = s.IsMedia && s.Item.IsMissing;
        if (step && _layered != _words && spot != _layered && !missing && L(_layered.Layer) is { IsLocked: false } left) left.IsOn = false;
        if (!byClock && spot != _staged && !missing && L("stage") is { IsOn: true, IsLocked: false } notes) { notes.IsOn = false; _lastClear?.Remove("stage"); }
        bool alone = !byClock || _layered == spot;
        if (!byClock) _place = _layered = spot;
        bool stays = missing || layer.IsLocked;
        spot.Set(index, stays ? before : null, keeps: stays);
        // The first builds that need no click wait until the slide is there.
        int builds = SlideBuilds.Of(s).Steps;
        if (!stays) (spot.Steps, spot.Step, spot.StepAt) = built ? (builds, builds, LongAgo) : (builds, 0, Controls.Rendering.FrameClock.Now + (TransitionSettings.For(s) is { IsCut: false } comes ? comes.Seconds : 0));
        if (missing) Note($"{s.Item.Title}: file missing, output did not change");
        else if (s.IsMedia && spot != _staged) { if (!layer.IsLocked) layer.IsOn = false; }
        else if (layer.IsLocked) Note($"{layer.Name} is locked, so its slide did not change");
        else
        {
            layer.Content = $"{s.Item.Title} · {s.Group}";
            layer.IsOn = true;
            _lastClear?.Remove(spot.Layer);
        }
        if (alone && spot != _words && spot != _staged && layer is { IsLocked: false, Area: null } && s.Media is { IsMissing: false, Kind: not MediaKind.Audio } && ScreensIn(ScreenGroup.Audience).Where(x => x.IsEnabled).All(x => LookCatalog.Find(x.Look) is var look && (look.ShowsLayer(spot.Layer) || !look.ShowsLayer("slide")))) L("slide").IsOn = false;
        if (spot == _staged && !byClock && ScreensIn(ScreenGroup.Stage).All(x => !x.IsEnabled)) Note($"{s.Item.Title}: no stage screen is on, so nobody sees this slide");
        if (spot != _staged && !s.IsMedia && s.Media is { IsMissing: true } gone) Note($"{gone.Name}: file missing, nothing played");
        bool startsGroup = StartsGroup(index);
        List<Macro> macros;
        _bringer = s;
        try
        {
            if (spot != _staged && s.Media is { IsMissing: false } m)
            {
                var (key, cue) = LayerCue.From(m);
                if (alone || Brings(before, key)) PutCue(key, cue);
            }
            macros = RunSlideActions(s);
        }
        finally { _bringer = null; }
        Raise(nameof(CanUndo));
        MarkLiveItem();
        Raise(nameof(LiveSlideIndex));
        Commit($"Slide: {s.Item.Title} · {s.Group}", "\uE8A5", clock: byClock ? s.Item : null);
        RaiseOutput();
        foreach (var macro in macros) RunMacro(macro, $"slide {NumberOf(index)} of {s.Item.Title}");
        if (s.Item != previousItem) FireTriggers(TriggerKind.ItemLive, s.Item.Title, $"{s.Item.Title} went live");
        if (startsGroup) FireTriggers(TriggerKind.GroupLive, s.Group, $"{s.Group} of {s.Item.Title} went live");
        FireDue();
    }

    /// <summary>
    /// Runs the actions of a cue. It has no words, so the layers stay as they are but for what the actions change. A macro starts after
    /// all the other actions, as on a slide.
    /// </summary>
    void TakeCue(int index, Slide s)
    {
        _place = _cued;
        _cued.Set(index);
        _bringer = s;
        List<Macro> macros;
        try { macros = RunSlideActions(s); }
        finally { _bringer = null; }
        Raise(nameof(CanUndo));
        MarkLiveItem();
        Raise(nameof(LiveSlideIndex));
        Commit($"Cue: {s.Item.Title}", ServiceItem.IconOf(ItemKind.Cue));
        RaiseOutput();
        foreach (var macro in macros) RunMacro(macro, $"the cue {s.Item.Title}");
        FireTriggers(TriggerKind.ItemLive, s.Item.Title, $"{s.Item.Title} went live");
        FireDue();
    }

    void MarkLiveItem()
    {
        foreach (var i in Items) i.IsLive = IsOnAir(i);
    }

    /// <summary>
    /// Adds a library presentation to the end of the service. It is the library's own item, so an edit in either place is an
    /// edit of the same presentation. A second use in one service gets its own object, with its own arrangement.
    /// </summary>
    /// <param name="under">The header that gets it as its last item; null for the last header.</param>
    /// <param name="index">The place under the header; null for its end.</param>
    public ServiceItem AddToService(LibraryEntry e, ServiceSection? under = null, int? index = null)
    {
        var item = Library.ForService(e.Id, e.Title);
        AddItem(item, under, index);
        return item;
    }

    /// <summary>Puts a video, an image, a shader or a live input in the service as an item of its own.</summary>
    public ServiceItem AddMedia(BinItem media, ServiceSection? under = null, int? index = null)
    {
        var item = MediaItem(media.Name, new SlideMedia(media.Kind, media.Name));
        AddItem(item, under, index);
        return item;
    }

    /// <summary>The section that new items join. A service that lost all its sections gets one.</summary>
    internal ServiceSection LastSection
    {
        get
        {
            if (Service.Count == 0) Service.Add(new("Service", []));
            return Service[^1];
        }
    }

    /// <summary>Puts a planned passage in the service, as its own item. No header gives the last one, and no index the end.</summary>
    public ServiceItem AddScripture(string reference, string translation, IList<Verse> verses, ScriptureOptions? options = null, ServiceSection? under = null, int? index = null)
    {
        var section = under is not null && Service.Contains(under) ? under : LastSection;
        var placed = ThemeCatalog.DressNew(ScriptureItem(Scripture.Match(reference, out _) ?? throw new ArgumentException($"{reference} is not in this app"), translation, verses, options ?? ScriptureOptions.Last, section.Name));
        AddItem(placed, section, index);
        Scripture.Remember(placed.Scripture!.Reference);
        return placed;
    }

    ServiceItem? _selected;
    /// <summary>
    /// The item the Show page outline selects: the live item, or the one the operator clicked to look at. A passage from
    /// search goes into it. Falls back to the live item before the Show page has opened.
    /// </summary>
    public ServiceItem? SelectedItem { get => _selected is { } s && Items.Contains(s) ? s : TakenItem; set => _selected = value; }

    /// <summary>
    /// What a passage from search does with the selected item: a presentation (the sermon notes) takes the verses as
    /// slides; any other item gets the passage as a new item after it.
    /// </summary>
    public string PassageAction => SelectedItem switch
    {
        { Kind: ItemKind.Presentation } p => $"Add to {p.Title}",
        { } i => $"Add after {i.Title}",
        _ => "Add to service",
    };

    /// <summary>
    /// Adds a passage from search to the selected item. In a presentation the slides go right after the live slide when
    /// that item is live, so Next shows the passage; otherwise they go at its end. With showNow the first passage slide goes
    /// live at once, for a verse the speaker reads before the operator can step to it. Requires: verses is not empty.
    /// Ensures: without showNow, the live slide stays the same slide.
    /// </summary>
    public void AddPassage(Passage passage, IList<Verse> verses, bool showNow = false, string translation = "KJV")
    {
        var o = ScriptureOptions.Last;
        var target = SelectedItem;
        Slide first;
        if (target is { Kind: ItemKind.Presentation })
        {
            var live = On(SpotOf(target));
            int at = live?.Item == target ? live.Number : target.Slides.Count;
            var look = target.Slides.Count > 0 ? target.Slides[Math.Min(at, target.Slides.Count - 1)] : null;
            var added = Scripture.Slides(passage, verses, o).Select(s => new Slide
            {
                Item = target, Group = s.Group, Text = s.Text, GroupColor = GroupPalette.Plum,
                BgA = look?.BgA ?? C(0x1f2937), BgB = look?.BgB ?? C(0x111827), Shader = look?.Shader ?? "",
            }).ToList();
            first = added[0];
            void Put(bool there)
            {
                if (there) target.Slides.InsertRange(Math.Min(at, target.Slides.Count), added); else target.Slides.RemoveAll(added.Contains);
                for (int i = 0; i < target.Slides.Count; i++) target.Slides[i].Number = i + 1;
                target.Detail = SlidesText(target.Slides.Count);
                RebuildSlides();
            }
            UndoStack.Edit.Do($"Add {Scripture.Reference(passage, verses)}", () => Put(true), () => Put(false));
        }
        else
        {
            var section = target is null ? LastSection : Service.First(s => s.Contains(target));
            var item = ThemeCatalog.DressNew(ScriptureItem(passage, translation, verses, o, section.Name));
            AddItem(item, section, target is null ? null : section.IndexOf(target) + 1);
            first = item.Slides[0];
        }
        Scripture.Remember(Scripture.Reference(passage, verses));
        if (showNow) TakeSlide(Slides.IndexOf(first));
    }

    internal static ServiceItem ScriptureItem(Passage passage, string translation, IList<Verse> verses, ScriptureOptions o, string section)
    {
        var reference = Scripture.Reference(passage, verses);
        var made = Make($"{reference} ({translation})", ItemKind.Scripture, section, VerseCount(verses.Count),
            Scripture.Slides(passage, verses, o), GroupPalette.Plum, C(0x3b1220), C(0x1a1030));
        var item = new ServiceItem
        {
            Title = made.Title, Kind = made.Kind, Section = section, Detail = made.Detail, Slides = made.Slides,
            Scripture = new ScriptureSource(passage, translation, verses.Min(v => v.Number), verses.Max(v => v.Number), o),
        };
        foreach (var sl in item.Slides) sl.Item = item;
        return item;
    }

    /// <summary>Rebuilds the flat slide list after the running order or an item's slides change. The live slides keep their places.</summary>
    public void RebuildSlides()
    {
        var kept = Spots.Select(spot => (Spot: spot, Wanted: spot.Wanted ?? PlaceAt(spot.Index), WasOn: SlideAt(spot.Index) is not null)).ToList();
        var after = _place.Index >= 0 && TakenItem is { } taken ? ItemsAfter(taken) : null;
        Slides.Clear();
        Slides.AddRange(Items.SelectMany(SongEdit.Playing));
        foreach (var (spot, wanted, wasOn) in kept) if (wanted is not null) KeepLive(spot, wanted, wasOn);
        if (_place.Index >= 0) _place.After = null; else _place.After ??= after;
        FollowDestination();
        ServiceChanged?.Invoke();
        RaiseOutput();
    }

    /// <summary>The items that play after this one, in order.</summary>
    List<ServiceItem> ItemsAfter(ServiceItem item) => Slides.Skip(FirstOf(item)).Select(s => s.Item).Distinct().Skip(1).ToList();

    /// <summary>
    /// Keeps the screen on the live slide after an edit, on the same repeat of it. If an edit removed the slide (typing in
    /// Reflow can) or the new arrangement leaves it out, the screen shows the slide now at its place in the same item, so
    /// the output does not go blank.
    /// </summary>
    void KeepLive(LiveSpot spot, LivePlace wanted, bool wasOn)
    {
        var at = Enumerable.Range(0, Slides.Count).Where(i => Slides[i] == wanted.Slide).ToList();
        if (at.Count > 0) { spot.Index = at[Math.Min(wanted.Nth, at.Count - 1)]; spot.Wanted = null; return; }
        if (!wasOn) return;
        spot.Wanted = wanted;
        int start = FirstOf(wanted.Slide.Item);
        // Another slide on the screens because of an edit: the operator did not click for it, so all of it is there.
        (spot.Steps, spot.StepAt) = (-1, LongAgo);
        spot.Index = start < 0 ? -1 : start + Math.Min(wanted.At, Slides.Count(s => s.Item == wanted.Slide.Item) - 1);
    }

    static string VerseCount(int n) => n == 1 ? "1 verse" : $"{n} verses";


    /// <param name="seconds">The whole seconds since the last tick: more than one after a stall, or after the PC slept.</param>
    public void Tick(int seconds = 1) { EngineTick(DateTime.Now, seconds); Ticked?.Invoke(); }
    /// <summary>Raised each second, after the timers moved. A stage screen draws its clock again.</summary>
    public event Action? Ticked;

    /// <summary>The user's own library, then the design scenarios, which are samples in memory.</summary>
    public static readonly string[] Scenarios = ["My library", "Sunday worship", "Nothing on air", "Many screens", "Long names"];

    /// <summary>
    /// Shows the library or a design scenario. Scenarios stress the design: empty, crowded and long text. Ensures: the library
    /// is saved before a scenario covers it. When that save fails, nothing changes.
    /// </summary>
    public void Load(string scenario)
    {
        if (scenario == Scenarios[0])
        {
            if (AppLibrary.Store is null) Announce($"The library is not open: {AppLibrary.Problem}");
            else AppLibrary.Resume();
            return;
        }
        if (!AppLibrary.Suspend()) { Announce($"The library is not saved, so the scenario did not open: {AppLibrary.SaveError}"); return; }
        Reset(scenario == "Many screens", scenario == "Long names");
        Samples.Fill(this, library: false, longNames: scenario == "Long names");

        // What is on air when the operator looks.
        _words.Set(Math.Min(9, Slides.Count - 1));
        void Fill(string key, string content) { L(key).Content = content; L(key).IsOn = true; }
        Messages[0].Render(TimerText);
        Fill("msg", scenario == "Long names" ? "Welcome! Grab a coffee in the lobby and say hello to someone new today" : Messages[0].Preview);
        Messages[0].IsShowing = L("msg").Content == Messages[0].Preview;
        ShowProp("Lower-third logo");
        Fill("slide", $"{LiveSlide!.Item.Title} · {LiveSlide.Group}");
        void Play(string name, double position)
        {
            var (_, layer, cue, _, _, _, _) = SourceCatalog.Find(name)!;
            PutCue(layer, cue);
            Transport.First(t => t.LayerKey == layer).Position = position;
        }
        Play("Worship loop (blue)", 17);
        Play("Abide with Me", 134);
        LastCued = null;
        _stageMessage = "Repeat chorus ×2, then bridge";
        if (scenario == "Many screens" && Slides.FindIndex(s => s.Item.IsAnnouncements) is >= 0 and var first)
        {
            _announced.Set(first);
            Fill("ann", $"{Announcement!.Item.Title} · {Announcement.Group}");
        }
        if (scenario == "Nothing on air")
        {
            foreach (var l in Layers) l.IsOn = false;
            foreach (var sc in ScreensIn(ScreenGroup.Stage)) sc.IsEnabled = false;
        }
        Finish(scenario, scenario == "Sunday worship" ? "Service opened" : $"Loaded {scenario}");
    }

    /// <summary>Empties the live state and every list of content, and puts back the built-in layers and the screens.</summary>
    internal void Reset(bool manyScreens = false, bool longNames = false)
    {
        _runs.Clear(); _due.Clear();
        _track = null; _selected = null; _lastClear = null; _dimOwner = null; _lastLook = null; LastCued = null;
        foreach (var spot in new[] { _words, _announced, _staged, _cued }) spot.Set(-1);
        _own.Clear();
        _place = _layered = _words;
        _customCount = 0; _cueOrder = 0; _props.Clear(); _stageMessage = ""; _lastClock = "";
        _dimmed.Clear(); _cues.Clear(); Transport.Clear();
        Service.Clear(); Slides.Clear(); Variables.Clear();
        ThemeCatalog.All.Clear(); PropCatalog.All.Clear(); StageLayout.All.Clear(); LookCatalog.All.Clear(); LookPresets.All.Clear(); GroupCatalog.All.Clear(); LabelCatalog.All.Clear(); ShaderCatalog.All.Clear(); MaskCatalog.All.Clear(); SavedStyles.All.Clear(); VideoInputs.All.Clear(); AudioInputs.All.Clear(); Captures.All.Clear();
        ClearGroups.Clear();
        Timers.Clear();
        Messages.Clear();
        Playlists.Clear();
        Macros.Clear();
        MacroCollections.Clear();
        Plans.All.Clear(); Library.Clear();
        Data.ShowMessage.VarText = n => Variable(n) is { } v ? Script.Text(v) : null;
        SetVariable("services", 0.0);

        Layers.Clear();
        Layers.Add(new Layer { Key = "msg", Kind = LayerKind.Messages, Name = "Messages", Glyph = "\uE8BD", Command = "ClearMessages" });
        Layers.Add(new Layer { Key = "props", Kind = LayerKind.Props, Name = "Props", Glyph = "\uECA5", Command = "ClearProps" });
        Layers.Add(new Layer { Key = "ann", Kind = LayerKind.Announcements, Name = "Announcements", Glyph = "\uE789", Command = "ClearAnnouncements" });
        Layers.Add(new Layer { Key = "slide", Kind = LayerKind.Slide, Name = "Slide", Glyph = "\uE8A5", Command = "ClearSlide" });
        Layers.Add(new Layer { Key = "media", Kind = LayerKind.Media, Name = "Media", Glyph = "\uE714", Command = "ClearMedia" });
        Layers.Add(new Layer { Key = "audio", Kind = LayerKind.Audio, Name = "Audio", Glyph = "\uEC4F", Command = "ClearAudio", IsVisual = false });
        Layers.Add(new Layer { Key = "stage", Kind = LayerKind.Stage, Name = "Stage only", Glyph = "\uE7F8", Command = "ClearStage", IsVisual = false });

        ScreensOnAtStart = true;
        // The outputs of the user's screens are not here, so a sample never shows on a real display.
        ScreenState New(string key, string name, ScreenGroup group, string look, bool on = true) => new(key, name, group, look, on, [], []);
        List<ScreenState> screens =
        [
            New("main", longNames ? "Main sanctuary projectors (left and right)" : "Main projectors", ScreenGroup.Audience, "Full"),
            New("lobby", longNames ? "Lobby and overflow room TVs" : "Lobby", ScreenGroup.Audience, "Lyrics only", false),
            New("stage", "Stage monitor", ScreenGroup.Stage, "Band"),
        ];
        if (manyScreens) screens =
        [
            .. screens,
            New("stream", "Livestream", ScreenGroup.Audience, "Lower third"),
            New("kids", "Kids wing", ScreenGroup.Audience, "Full", false),
            New("conf", "Confidence", ScreenGroup.Stage, "Pastor"),
        ];
        // No view looks until the whole reset is done.
        bool quiet = _quiet;
        _quiet = true;
        SetScreens([.. screens]);
        _preview = Screens[0];
        _quiet = quiet;
        foreach (var key in new[] { "media", "audio" }) Transport.Add(new TransportSource { LayerKey = key, Name = L(key).Name, Glyph = L(key).Glyph });
    }

    /// <summary>Opens the library's service with nothing on air. Requires: the content of the library is loaded.</summary>
    internal void StartLibrary(ServicePlan plan)
    {
        foreach (var p in Plans.All) p.IsCurrent = p == plan;
        FillService(plan);
        Finish(Scenarios[0], $"{plan.Name} opened");
    }

    /// <summary>Tells every view that all of it changed, and starts the macros that run when a service opens.</summary>
    void Finish(string scenario, string summary)
    {
        foreach (var t in Timers) t.Tick(DateTime.Now);
        foreach (var m in Messages) m.Render(TimerText);
        foreach (var m in Macros) m.Reindent();
        MarkLiveItem();
        Trash.Clear();
        UndoStack.Edit.Clear();
        History.Clear();
        Commit(summary, "\uE8F1");
        _scenario = scenario;
        // Raised also when the same scenario loads again, because its content is new.
        Raise(nameof(Scenario));
        NotifyClearGroups();
        foreach (var name in new[] { nameof(CanUndo), nameof(PreviewScreen), nameof(LiveSlideIndex), nameof(AudienceOn), nameof(StageOn), nameof(StageMessage), nameof(ServiceName) }) Raise(name);
        ServiceChanged?.Invoke();
        RaiseOutput();
        FireTriggers(TriggerKind.ShowOpens, "", $"the {ServiceName} service opened");
    }

    /// <summary>Puts a plan's presentations in the running order. One that is in it twice gets an object for each place.</summary>
    internal void FillService(ServicePlan plan)
    {
        FillSections(plan);
        Slides.Clear();
        Slides.AddRange(Items.SelectMany(SongEdit.Playing));
    }

    /// <summary>
    /// Shows a new running order of the open service. The live slide keeps its place. Requires: the item on the screen is still
    /// in the plan.
    /// </summary>
    internal void RefillService(ServicePlan plan)
    {
        AppLibrary.Read(() => FillSections(plan, Items.OrderByDescending(IsOnAir).ToList()));
        RebuildSlides();
        MarkLiveItem();
        Raise(nameof(ServiceName));
    }

    /// <param name="plan">The running order.</param>
    /// <param name="keep">Items that a place takes before the library's own, so that an item on the screen stays the same object.</param>
    void FillSections(ServicePlan plan, List<ServiceItem>? keep = null)
    {
        var before = Items.ToList();
        Service.Clear();
        foreach (var s in plan.Sections)
        {
            var section = new ServiceSection(s.Name, []) { Color = s.Color };
            Service.Add(section);
            foreach (var entry in s.Items)
            {
                var item = keep?.Find(i => i.Id == entry.Presentation);
                if (item is null) item = Library.ForService(entry.Presentation, entry.Title);
                else { keep!.Remove(item); item.UseDefaultArrangement(); }
                item.Section = section.Name;
                if (item.Arrangements.FirstOrDefault(a => a.Id == entry.Arrangement) is { } chosen) item.Arrangement = chosen.Name;
                section.Add(item);
            }
        }
        foreach (var left in before.Where(i => !Items.Contains(i))) Library.LeaveService(left);
    }

    /// <summary>Follows renamed items in what the screens show now and in the history.</summary>
    internal void RenameLive(Func<ContentKind, string, string> map)
    {
        string Cue(string source) => source.Length == 0 ? source : map(ContentKind.MediaCue, source);
        LayerCue Follow(LayerCue cue) => Cue(cue.Source) is var now && now != cue.Source && SourceCatalog.Find(now) is { } e ? cue with { Source = now, Title = e.Cue.Title } : cue;
        foreach (var (key, cue) in _cues.ToList())
        {
            var now = Follow(cue);
            if (ReferenceEquals(now, cue)) continue;
            _cues[key] = now;
            if (Layers.FirstOrDefault(l => l.Key == key) is { } layer) layer.Content = layer.IsVideo ? now.Source : now.Title;
            if (Transport.FirstOrDefault(t => t.LayerKey == key) is { } t && t.Title == cue.Title) t.Title = now.Title;
        }
        foreach (var l in Layers)
        {
            if (l.Held is { } held) l.Held = Follow(held);
            // A layer that did not play since the start has the name of its file, and no cue yet.
            if (l.IsVideo && !_cues.ContainsKey(l.Key) || l.Kind == LayerKind.Shader) l.Content = Cue(l.Content);
        }
        List<LiveProp> Named(IReadOnlyList<LiveProp> all) => [.. all.Select(p => p with { Name = map(ContentKind.Prop, p.Name) })];
        static string TextOf(IEnumerable<LiveProp> all) => string.Join(", ", all.Where(p => p.IsOn).Select(p => p.Name));
        var props = Named(_props);
        _props.Clear();
        _props.AddRange(props);
        L("props").Content = PropText;
        if (_track is { } track) _track = track with { Name = Cue(track.Name) };
        if (_lastLook is { } look) _lastLook = map(ContentKind.Look, look);
        foreach (var s in Screens) s.Look = map(s.Group == ScreenGroup.Stage ? ContentKind.StageLayout : ContentKind.LayerSet, s.Look);
        foreach (var spot in Spots) if (On(spot) is { IsMedia: false } live) L(spot.Layer).Content = $"{live.Item.Title} · {live.Group}";
        LayerState Layer(string key, LayerState s)
        {
            var cue = s.Cue is { } c ? Follow(c) : null;
            if (key == "props") return Named(s.Props) is var now ? s with { Props = now, Content = TextOf(now) } : s;
            var content = cue is not null && !ReferenceEquals(cue, s.Cue) ? s.Content == s.Cue!.Source ? cue.Source : cue.Title : s.Content;
            return s with { Cue = cue, Content = content };
        }
        foreach (var o in History.SelectMany(h => new[] { h.After, h.BeforeMacro }).OfType<OutputSnapshot>())
            o.Follow(Layer, (screen, set) => map(Screens.FirstOrDefault(s => s.Key == screen)?.Group == ScreenGroup.Stage ? ContentKind.StageLayout : ContentKind.LayerSet, set));
        RaiseOutput();
    }

    void OnScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Screen.IsEnabled)) { Raise(nameof(AudienceOn)); Raise(nameof(StageOn)); }
        RaiseOutput();
    }

    /// <summary>Builds an item and its slides. Songs color each slide by its group.</summary>
    internal static ServiceItem Make(string title, ItemKind kind, string section, string detail, (string group, string text)[] slides,
        Color? color = null, Color? background = null, Color? backgroundEnd = null, Color[]? groupColors = null)
    {
        var item = new ServiceItem
        {
            Title = title, Kind = kind, Section = section, Detail = detail,
        };
        for (int i = 0; i < slides.Length; i++)
        {
            var c = groupColors?[i] ?? color ?? GroupPalette.Slate;
            var (ba, bb) = groupColors is null ? (background ?? C(0x1f2937), backgroundEnd ?? C(0x0b1220)) : Bg(c);
            item.Slides.Add(new Slide { Item = item, Number = i + 1, Group = slides[i].group, Text = slides[i].text, GroupColor = c, BgA = ba, BgB = bb,
                IsTransparent = kind is ItemKind.Song or ItemKind.Scripture });
        }
        if (item.IsSong) SongEdit.EnsureArrangements(item);
        return item;
    }

    /// <summary>A service item that plays one bin item and has no words.</summary>
    internal static ServiceItem MediaItem(string title, SlideMedia media)
    {
        var item = new ServiceItem { Title = title, Kind = ItemKind.Media, Section = Library.SectionName };
        item.Slides.Add(new Slide { Item = item, Number = 1, Group = media.KindName, GroupColor = GroupPalette.Slate, BgA = C(0x1d2b53), BgB = C(0x0f172a), IsMedia = true, IsTransparent = true, Media = media });
        return item;
    }

    /// <summary>A cue with these actions. Each one must be a step that a slide can carry.</summary>
    internal static ServiceItem CueItem(string title, params MacroStep[] actions)
    {
        var item = new ServiceItem { Title = title, Kind = ItemKind.Cue, Section = Library.SectionName };
        var card = new Slide { Item = item, Number = 1, Group = CueGroup, GroupColor = GroupPalette.Slate, BgA = C(0x1f2937), BgB = C(0x111827), IsMedia = true };
        foreach (var step in actions) card.Actions.InsertExisting(card.Actions.Count, step);
        item.Slides.Add(card);
        return item;
    }
    internal const string CueGroup = "Cue";

    /// <summary>An item that keeps the place of something that comes later.</summary>
    internal static ServiceItem ToDoItem(string title)
    {
        var item = CueItem(title);
        (item.IsToDo, item.Slides[0].IsEnabled) = (true, false);
        return item;
    }

    static (Color, Color) Bg(Color c) => (Color.FromArgb(255, (byte)(c.R * 0.3), (byte)(c.G * 0.3), (byte)(c.B * 0.35)), Color.FromArgb(255, 0x1b, 0x16, 0x2b));

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
