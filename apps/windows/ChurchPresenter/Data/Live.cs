using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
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
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    /// <summary>A memberwise copy shares the original's listeners; a copy calls this so it starts with none.</summary>
    protected void DetachHandlers() => PropertyChanged = null;
}

/// <summary>One output layer. Stack order is the order of <see cref="LiveState.Layers"/>, top first.</summary>
/// <summary>
/// What a layer draws. The first six are the built-in layers. The rest are layers the operator adds:
/// ProPresenter has a fixed set of layers; here a church can add, for example, a second video layer for a sign
/// language interpreter, a color wash to dim everything, a shader layer, or a ticker of text.
/// </summary>
public enum LayerKind { Messages, Props, Announcements, Slide, Media, Audio, Text, Shader, Color, Video }

public sealed class Layer : Observable
{
    public string Key { get; init; } = "";
    string _name = "";
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(ToolTip)); } }
    public string Glyph { get; init; } = "";
    public LayerKind Kind { get; init; }
    public bool IsCustom => Kind >= LayerKind.Text;
    public bool IsText => Kind == LayerKind.Text;
    public bool IsShader => Kind == LayerKind.Shader;
    public bool IsColor => Kind == LayerKind.Color;
    public bool IsVideo => Kind == LayerKind.Video;
    public string KindName => Kind switch
    {
        LayerKind.Text => "Text", LayerKind.Shader => "GPU shader", LayerKind.Color => "Color wash", LayerKind.Video => "Video box",
        LayerKind.Audio => "Built in · audio", _ => "Built in",
    };
    double _opacity = 1;
    /// <summary>How strongly the layer shows, 0 to 1. Every layer has it, so a lower third can sit at 80% over video.</summary>
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0, 1)); }
    double _fade;
    /// <summary>Seconds the next opacity change takes on screen. A macro sets it to fade a layer in or out.</summary>
    public double FadeSeconds { get => _fade; set => Set(ref _fade, value); }
    public static string KindGlyph(LayerKind k) => k switch
    {
        LayerKind.Text => "\uE8D2", LayerKind.Shader => "\uE790", LayerKind.Color => "\uE706", LayerKind.Video => "\uE714", _ => "\uE81E",
    };
    public string Shortcut { get; init; } = "";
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
/// The two output groups. The title bar toggles a whole group; each screen in it can also be turned off.
/// A screen sends only while its group and the screen itself are both on.
/// </summary>
public enum ScreenGroup { Audience, Stage }

public enum GroupPower { Off, Some, All }

/// <summary>A physical display, or a virtual output (NDI) that has no display of its own.</summary>
public enum ScreenConnection { Display, Virtual }

public sealed class Screen : Observable
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public ScreenGroup Group { get; init; }
    public ScreenConnection Connection { get; init; }
    /// <summary>Display or source and its size, for example "Display 2 · 1920×1080".</summary>
    public string Device { get; init; } = "";
    /// <summary>Audience screens: the look. Stage screens: the stage layout.</summary>
    string _look = "";
    /// <summary>Audience screens: the look. A macro can change it live.</summary>
    // A ComboBox sends null while its list loads; a screen always has a look, so that value is ignored.
    public string Look { get => _look; set { if (!string.IsNullOrEmpty(value) && Set(ref _look, value)) { Raise(nameof(LookLabel)); Raise(nameof(Summary)); LiveState.Current?.NotifyOutput(); } } }
    /// <summary>The layers this screen's look leaves out. Stage screens draw their own layout, so they hide none.</summary>
    public string[] Hides => Group == ScreenGroup.Stage ? [] : LookCatalog.Hides(Look);
    bool _enabled = true;
    public bool IsEnabled { get => _enabled; set => Set(ref _enabled, value); }
    public bool IsVirtual => Connection == ScreenConnection.Virtual;
    public string Glyph => IsVirtual ? "\uE968" : Group == ScreenGroup.Stage ? "\uE7F8" : "\uE7F4";
    // "Look" names the preset for all audience screens (see LookPresets); one screen's choice is its layer set.
    public string LookLabel => Group == ScreenGroup.Stage ? $"Layout: {Look}" : $"Layers: {Look}";
    public string Summary => $"{Device} · {LookLabel}";
    public string LookHeader => Group == ScreenGroup.Stage ? "Stage layout" : "Layers";
    public string LookDescription => Group == ScreenGroup.Stage ? "What the stage sees: current and next slide, clock, timers" : "Which layers this screen shows";
    public string[] LookOptions => Group == ScreenGroup.Stage ? StageLayout.All.Select(l => l.Name).ToArray() : LookCatalog.All.Select(l => l.Name).ToArray();
    public string SourceHeader => IsVirtual ? "NDI source" : "Display";
    public string[] SourceOptions => IsVirtual ? ["NDI · 1920×1080", "NDI · 1280×720"] : ["Display 2 · 1920×1080", "Display 3 · 1920×1080", "Display 4 · 1920×1080"];
    public static readonly string[] Looks = ["Full", "Lyrics only", "Lower third", "Announcements only", "Clean feed"];
}

public enum ItemKind { Song, Presentation, Scripture, Media }

/// <summary>One slide of a service item. Media items have one card that plays the file.</summary>
public sealed class Slide : Observable
{
    public ServiceItem Item { get; set; } = null!;
    int _number;
    string _group = "", _text = "", _label = "", _hotKey = "";
    Color _groupColor;
    bool _enabled = true;
    public int Number { get => _number; set { if (Set(ref _number, value)) { Raise(nameof(NumberText)); Raise(nameof(Label)); } } }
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
    /// <summary>A single key that takes this slide live; empty for none.</summary>
    public string HotKey { get => _hotKey; set => Set(ref _hotKey, value); }
    ObservableCollection<CanvasObject>? _objects;
    /// <summary>The objects on the slide, top last. Made on first use, with the words object first.</summary>
    public ObservableCollection<CanvasObject> Objects => _objects ??= [CanvasObject.SlideText(this)];
    public Color BgA { get; init; }
    public Color BgB { get; init; }
    public bool IsMedia { get; init; }
    public string Length { get; init; } = "";
    /// <summary>
    /// The slide has no background of its own: what is on the layers behind it shows through on the screens.
    /// Thumbnails draw a checkerboard there, or the operator's thumbnail background color.
    /// </summary>
    public bool IsTransparent { get; init; }
    /// <summary>The media action that fires with this slide, if any. Its picture shows behind the slide in the thumbnail.</summary>
    public SlideMedia? Media { get; set; }
    /// <summary>The other actions that fire, in order, after the words and the media action when the slide goes live.</summary>
    public SlideActionList Actions { get; } = new();
    /// <summary>A GPU shader drawn behind the slide's words, by name in ShaderCatalog; empty for none.</summary>
    public string Shader { get; set; } = "";
    public string Label => $"{Number} · {Group}";
    public string NumberText => Number.ToString();
    /// <summary>An operator note, shown in Table view only. Never sent to a screen.</summary>
    public string Notes { get; set; } = "";
    /// <summary>The first slide of a run of one group, in the order the slides are written. The show has its own order: see LiveState.StartsGroup.</summary>
    public bool IsGroupStart => Number == 1 || Item.Slides[Number - 2].Group != Group;
}

public enum MediaKind { Video, Image, Audio }

/// <summary>
/// A media action on a slide: the file it plays and, for video and images, a still for the thumbnail.
/// Picture is an app asset path; empty for audio, or when the file is missing.
/// </summary>
public sealed record SlideMedia(MediaKind Kind, string FileName, string Length = "", string Picture = "")
{
    public string Glyph => Kind switch { MediaKind.Video => "\uE714", MediaKind.Image => "\uEB9F", _ => "\uE8D6" };
    public string KindName => Kind switch { MediaKind.Video => "Video", MediaKind.Image => "Image", _ => "Audio" };
}

public sealed class ServiceItem : Observable
{
    public string Title { get; set; } = "";
    public string Glyph { get; init; } = "";
    public string Detail { get; set; } = "";
    /// <summary>The service section that holds the item; "Library" for an item opened from the library and not in the service.</summary>
    public string Section { get; set; } = "";
    public ItemKind Kind { get; init; }
    string _arrangement = "";
    /// <summary>The arrangement the Show page plays, by name.</summary>
    public string Arrangement { get => _arrangement; set { if (Set(ref _arrangement, value)) Raise(nameof(OutlineDetail)); } }
    /// <summary>The item's arrangements; empty until <see cref="SongEdit.EnsureArrangements"/> makes them.</summary>
    public ObservableCollection<SongArrangement> Arrangements { get; } = [];
    /// <summary>The groups the item had after its last edit, so the next edit can tell which group is new.</summary>
    public IReadOnlyList<string>? KnownGroups { get; set; }
    string _theme = "";
    /// <summary>The theme slide the item uses, as "Theme/Slide"; empty for none.</summary>
    public string Theme { get => _theme; set => Set(ref _theme, value); }
    /// <summary>Raised after an edit changes the item's slides, their order or their words.</summary>
    public event Action? SlidesChanged;
    public void RaiseSlidesChanged() => SlidesChanged?.Invoke();
    public bool IsMissing { get; init; }
    public List<Slide> Slides { get; init; } = [];
    public bool IsSong => Kind == ItemKind.Song;
    /// <summary>The passage behind a scripture item; null for other items.</summary>
    public ScriptureSource? Scripture { get; set; }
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
    public string OutlineDetail => Kind switch { ItemKind.Song => Arrangement, ItemKind.Media => Detail, _ => "" };
    bool _live;
    /// <summary>True for the item that holds the live slide. The outline shows it as the selected row.</summary>
    public bool IsLive { get => _live; set => Set(ref _live, value); }

    /// <summary>
    /// The key that jumps to each group, as ProPresenter's group hotkeys do. A numbered group takes its number
    /// (Verse 2 is 2); any other takes the first letter of its name that the item has not used (Chorus is C,
    /// then Coda is O). Ensures: each key belongs to one group of this item; a group with no free key has none.
    /// </summary>
    public IReadOnlyDictionary<string, char> GroupKeys()
    {
        var map = new Dictionary<string, char>();
        var used = new HashSet<char>();
        foreach (var group in Slides.Select(s => s.Group).Distinct())
        {
            char last = group.Length > 0 ? group[^1] : ' ';
            if (char.IsAsciiDigit(last) && (group.Length == 1 || !char.IsAsciiDigit(group[^2])) && used.Add(last)) { map[group] = last; continue; }
            foreach (var ch in group.ToUpperInvariant())
                if (ch is >= 'A' and <= 'Z' && used.Add(ch)) { map[group] = ch; break; }
        }
        return map;
    }

    /// <summary>The group a key jumps to in this item, or null.</summary>
    public string? GroupForKey(char key) => GroupKeys().FirstOrDefault(kv => kv.Value == key).Key;
}

public sealed class ServiceSection : List<ServiceItem>
{
    public ServiceSection(string name, List<ServiceItem> items) : base(items) => Name = name;
    public string Name { get; }
}

/// <summary>
/// What one media-type layer (media, announcements, audio) plays. A new cue on a layer replaces the one before it.
/// Picture is an app asset path for the output; without one the output draws the two tint colors.
/// </summary>
public sealed record LayerCue(string Title, MediaKind Kind, double Duration = 0, bool Loop = false, string Picture = "", Color? TintA = null, Color? TintB = null)
{
    /// <summary>"m:ss" to seconds; empty for an image or a live input.</summary>
    public static double Seconds(string length)
    {
        var parts = length.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out var m) && int.TryParse(parts[1], out var sec) ? m * 60 + sec : 0;
    }

    /// <summary>The cue for a slide's media action. Video and images go to the media layer; audio to the audio layer.</summary>
    public static (string Layer, LayerCue Cue) From(SlideMedia m) =>
        (m.Kind == MediaKind.Audio ? "audio" : "media", new LayerCue(m.FileName, m.Kind, Seconds(m.Length), m.FileName.Contains("Loop", StringComparison.OrdinalIgnoreCase), m.Picture));
}

/// <summary>A timed source the transport card drives: media, announcements or audio.</summary>
/// <summary>The play state of one timed layer (media, announcements, audio, a custom video box), driven by the transport bar.</summary>
public sealed class TransportSource : Observable
{
    public string LayerKey { get; init; } = "";
    public string Name { get; set; } = "";
    public string Glyph { get; set; } = "";
    /// <summary>Rises with every new cue. The transport bar shows the highest one on air, so it follows the last cue.</summary>
    public int CueOrder { get; set; }
    string _title = "";
    public string Title { get => _title; set => Set(ref _title, value); }
    double _duration;
    public double Duration { get => _duration; set => Set(ref _duration, value); }
    double _pos;
    public double Position { get => _pos; set { if (Set(ref _pos, value)) Raise(nameof(TimeText)); } }
    bool _playing;
    public bool IsPlaying { get => _playing; set => Set(ref _playing, value); }
    bool _loop;
    public bool IsLooping { get => _loop; set => Set(ref _loop, value); }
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
    /// <summary>The operator's clear groups, shown as buttons on the clear panel. Clear all is separate and fixed.</summary>
    public ObservableCollection<ClearGroup> ClearGroups { get; } = [];
    /// <summary>Raised after any edit to the clear groups, so the clear panel redraws its group buttons.</summary>
    public event Action? ClearGroupsChanged;
    public void NotifyClearGroups() => ClearGroupsChanged?.Invoke();

    /// <summary>Removes a clear group. Ctrl+Z or "Undo delete" on a clear group's menu puts it back in its place.</summary>
    public void RemoveClearGroup(ClearGroup g)
    {
        int at = ClearGroups.IndexOf(g);
        if (at < 0) return;
        ClearGroups.RemoveAt(at);
        NotifyClearGroups();
        Trash.Push("cleargroups", $"clear group {g.Name}", () =>
        {
            if (ClearGroups.Contains(g)) return;
            foreach (var k in g.Keys.Where(k => Layers.All(l => l.Key != k)).ToList()) g.Keys.Remove(k);
            ClearGroups.Insert(Trash.At(at, ClearGroups.Count), g);
            NotifyClearGroups();
        });
    }
    public ObservableCollection<Screen> Screens { get; } = [];
    /// <summary>Every slide of the service, item after item. Next on an item's last slide takes the next item's first.</summary>
    /// <summary>The slides the show plays, in order. A song follows its arrangement, so a slide can be here more than once: use the index, not IndexOf.</summary>
    public List<Slide> Slides { get; } = [];
    public List<ServiceSection> Service { get; } = [];
    public IEnumerable<ServiceItem> Items => Service.SelectMany(s => s);
    public List<TransportSource> Transport { get; } = [];
    public string ServiceName { get; private set; } = "Sunday 9:00";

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
        foreach (var s in ScreensIn(ScreenGroup.Audience))
            if (look.Layers.TryGetValue(s.Key, out var set)) s.Look = set;
        _lastLook = look.Name;
        Log($"Look {look.Name}");
        Commit($"Look: {look.Name}", "\uE890");
        RaiseOutput();
        return true;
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
    int _liveSlide = 9;
    public int LiveSlideIndex { get => _liveSlide; set { _liveWanted = null; if (Set(ref _liveSlide, value)) RaiseOutput(); } }
    /// <summary>Where a live slide stood: the slide, how many times it had already played in its item, and its place in the item.</summary>
    sealed record LivePlace(Slide Slide, int Nth, int At);
    // A live slide that an edit or another arrangement removed. An undo can bring it back, and then it goes on screen again.
    LivePlace? _liveWanted;
    public Slide? LiveSlide => LiveSlideIndex >= 0 && LiveSlideIndex < Slides.Count ? Slides[LiveSlideIndex] : null;
    public Slide? NextSlide => LiveSlideIndex + 1 < Slides.Count ? Slides[LiveSlideIndex + 1] : null;
    public ServiceItem? LiveItem => LiveSlide?.Item;

    /// <summary>The slide's number in its item as the show plays it. Requires: index is in Slides.</summary>
    public int NumberOf(int index) => index - FirstOf(Slides[index].Item) + 1;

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

    /// <summary>Slides of the song the Edit page opens.</summary>
    public List<Slide> EditSlides => Items.First(i => i.IsSong).Slides;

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
    /// The same file already on air keeps playing from where it is, so retaking a slide does not restart its loop.
    /// Raises no event; callers raise OutputChanged once after all their layer changes.
    /// </summary>
    bool PutCue(string key, LayerCue cue)
    {
        var layer = L(key);
        if (layer.IsLocked && !(layer.IsOn && _cues.TryGetValue(key, out var kept) && kept.Title == cue.Title))
        {
            layer.Held = cue;
            Skip($"{layer.Name} is locked: held {cue.Title}");
            return false;
        }
        bool same = layer.IsOn && _cues.TryGetValue(key, out var old) && old.Title == cue.Title;
        _cues[key] = cue;
        layer.Content = cue.Title;
        layer.IsOn = true;
        _lastClear?.Remove(key); // Undo must not bring back what this cue replaced.
        // A retake of the file already on air is not a new cue: it keeps its place and does not pull the transport.
        if (!same && !_dry) TrackCue(key, cue);
        return true;
    }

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
        t.IsLooping = cue.Loop;
        t.Position = 0;
        t.IsPlaying = cue.Duration > 0;
        t.CueOrder = ++_cueOrder;
        LastCued = key;
        CueCount++;
    }

    /// <summary>Cues a source from a bin or a macro on its layer, replacing what played there.</summary>
    public void Cue(string key, LayerCue cue)
    {
        if (PutCue(key, cue)) Commit($"{L(key).Name}: {cue.Title}", key == "audio" ? "\uEC4F" : "\uE714");
        Raise(nameof(CanUndo));
        RaiseOutput();
    }
    public void NotifyOutput() => RaiseOutput();

    LiveState() => Load("Sunday worship");

    /// <summary>Clears the named layers, locked or not: the operator asked for exactly these.</summary>
    public void Clear(params string[] keys) => ClearCore(keys, skipLocked: false);

    /// <summary>Clear all, and every macro clear, skip locked layers. That is what a lock is for.</summary>
    public void ClearAll() => ClearCore(Layers.Select(l => l.Key).ToArray(), skipLocked: true);

    /// <summary>A clear group from the Clear all menu: the layers of the given kinds, skipping locked ones as Clear all does.</summary>
    public void ClearKinds(Func<Layer, bool> which) => ClearCore(Layers.Where(which).Select(l => l.Key).ToArray(), skipLocked: true);

    /// <summary>A clear group's button: its layers, skipping locked ones as Clear all does.</summary>
    public void ClearGroupLayers(ClearGroup g) => ClearKinds(l => g.Keys.Contains(l.Key));

    void ClearCore(string[] keys, bool skipLocked)
    {
        var cleared = keys.Where(k => L(k).IsOn && !(skipLocked && L(k).IsLocked)).ToList();
        if (cleared.Count == 0) return;
        // A clear by hand is quick, even after a macro faded that layer slowly.
        foreach (var k in cleared) { if (_inMacro == 0) L(k).FadeSeconds = 0; L(k).IsOn = false; }
        if (cleared.Contains("msg")) foreach (var m in Messages) m.IsShowing = false;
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
    /// Ctrl+Z: undoes the newest of the last clear and the last delete. A delete made before the clear never
    /// comes back in place of the cleared layers.
    /// </summary>
    public void UndoLast()
    {
        var deleted = Trash.Latest;
        if (deleted is not null && (!CanUndo || deleted.Time > LastClearTime)) Trash.Undo();
        else Undo();
    }

    public void Undo()
    {
        if (_lastClear is null) return;
        foreach (var k in _lastClear) L(k).IsOn = true;
        _lastClear = null;
        Raise(nameof(CanUndo));
        Commit("Undid the clear", "\uE7A7");
        RaiseOutput();
    }

    /// <summary>
    /// Takes a slide of the service live, layer by layer as ProPresenter does:
    /// the slide's words replace the slide layer, and its media action replaces what plays on that action's layer
    /// (video and images on media, audio on audio). Layers the slide has nothing for keep playing, so a text slide
    /// leaves the background loop running. A media card has no words: it empties the slide layer.
    /// A missing file cannot replace anything: a missing media card leaves every layer as it was (the words stay up)
    /// and only moves the live position, so Next carries on past it.
    /// </summary>
    public void TakeSlide(int index)
    {
        if (index < 0 || index >= Slides.Count) return;
        var previousItem = LiveSlide?.Item;
        _liveSlide = index;
        _liveWanted = null;
        var s = Slides[index];
        var slide = L("slide");
        if (s.IsMedia && s.Item.IsMissing) Note($"{s.Item.Title}: file missing, output did not change");
        else if (s.IsMedia) slide.IsOn = false;
        else
        {
            slide.Content = $"{s.Item.Title} · {s.Group}";
            slide.IsOn = true;
            _lastClear?.Remove("slide");
        }
        if (s.Media is { } m && !s.Item.IsMissing)
        {
            var (key, cue) = LayerCue.From(m);
            PutCue(key, cue);
        }
        bool startsGroup = StartsGroup(index);
        var macros = RunSlideActions(s);
        Raise(nameof(CanUndo));
        MarkLiveItem();
        Raise(nameof(LiveSlideIndex));
        Commit($"Slide: {s.Item.Title} · {s.Group}", "\uE8A5");
        RaiseOutput();
        foreach (var macro in macros) RunMacro(macro, $"slide {NumberOf(index)} of {s.Item.Title}");
        if (s.Item != previousItem) FireTriggers(TriggerKind.ItemLive, s.Item.Title, $"{s.Item.Title} went live");
        if (startsGroup) FireTriggers(TriggerKind.GroupLive, s.Group, $"{s.Group} of {s.Item.Title} went live");
    }

    void MarkLiveItem()
    {
        var live = L("slide").IsOn || (LiveSlide?.IsMedia ?? false) ? LiveItem : null;
        foreach (var i in Items) i.IsLive = i == live;
    }

    /// <summary>Adds a library presentation to the end of the service.</summary>
    public ServiceItem AddToService(LibraryEntry e)
    {
        var section = Service[^1];
        var item = FromLibrary(e, section.Name);
        section.Add(item);
        Slides.AddRange(SongEdit.Playing(item));
        ServiceChanged?.Invoke();
        return item;
    }

    /// <summary>
    /// Builds the item for a library entry without putting it in the service, so the Edit page can open it alone. Ensures: a
    /// song gets its words and a color for each group, a scripture entry gets its KJV verses, a presentation gets its written
    /// slides, and every item gets the entry's theme slide if it exists.
    /// </summary>
    public static ServiceItem FromLibrary(LibraryEntry e, string section)
    {
        var song = e.Kind == ItemKind.Song;
        var item = e.Kind == ItemKind.Scripture && Scripture.Match(e.Reference, out var verses) is { } passage
            ? ScriptureItem(passage, "KJV", verses, new ScriptureOptions(), section)
            : e.Parts.Length > 0 && song
            ? Make(e.Title, e.Kind, section, "Default", "Default", e.Parts.Select(l => (l.Group, l.Text)).ToArray(), null, default, default,
                e.Parts.Select(l => GroupPalette.For(l.Group)).ToArray())
            : e.Parts.Length > 0
            ? Make(e.Title, e.Kind, section, "", e.Parts.Length == 1 ? "1 slide" : $"{e.Parts.Length} slides", e.Parts.Select(l => (l.Group, l.Text)).ToArray(),
                GroupPalette.Slate, C(0x1f2937), C(0x0b1220))
            : Make(e.Title, e.Kind, section, song ? "Default" : "", song ? "Default" : $"{e.Slides} slides",
                Enumerable.Range(1, Math.Max(1, e.Slides)).Select(n => ($"Slide {n}", $"{e.Title}\nSlide {n}")).ToArray(), GroupPalette.Slate, C(0x1f2937), C(0x111827));
        if (ThemeCatalog.Find(e.Theme) is not null) item.Theme = e.Theme;
        return item;
    }

    /// <summary>Puts a planned passage at the end of the service, as its own item.</summary>
    public ServiceItem AddScripture(string reference, string translation, IList<Verse> verses, ScriptureOptions? options = null)
    {
        var placed = ScriptureItem(Scripture.Find(reference).passage, translation, verses, options ?? ScriptureOptions.Last, Service[^1].Name);
        Service[^1].Add(placed);
        Scripture.Remember(placed.Scripture!.Reference);
        RebuildSlides();
        return placed;
    }

    ServiceItem? _selected;
    /// <summary>
    /// The item the Show page outline selects: the live item, or the one the operator clicked to look at. A passage from
    /// search goes into it. Falls back to the live item before the Show page has opened.
    /// </summary>
    public ServiceItem? SelectedItem { get => _selected is { } s && Items.Contains(s) ? s : LiveItem; set => _selected = value; }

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
            var live = LiveSlide;
            int at = live?.Item == target ? live.Number : target.Slides.Count;
            var look = target.Slides.Count > 0 ? target.Slides[Math.Min(at, target.Slides.Count - 1)] : null;
            var added = Scripture.Slides(passage, verses, o).Select(s => new Slide
            {
                Item = target, Group = s.Group, Text = s.Text, GroupColor = GroupPalette.Plum,
                BgA = look?.BgA ?? C(0x1f2937), BgB = look?.BgB ?? C(0x111827), Shader = look?.Shader ?? "",
            }).ToList();
            first = added[0];
            target.Slides.InsertRange(at, added);
            for (int i = 0; i < target.Slides.Count; i++) target.Slides[i].Number = i + 1;
            target.Detail = $"{target.Slides.Count} slides";
        }
        else
        {
            var section = target is null ? Service[^1] : Service.First(s => s.Contains(target));
            var item = ScriptureItem(passage, translation, verses, o, section.Name);
            section.Insert(target is null ? section.Count : section.IndexOf(target) + 1, item);
            first = item.Slides[0];
        }
        Scripture.Remember(Scripture.Reference(passage, verses));
        RebuildSlides();
        if (showNow) TakeSlide(Slides.IndexOf(first));
    }

    static ServiceItem ScriptureItem(Passage passage, string translation, IList<Verse> verses, ScriptureOptions o, string section)
    {
        var reference = Scripture.Reference(passage, verses);
        var made = Make($"{reference} ({translation})", ItemKind.Scripture, section, "", VerseCount(verses.Count),
            Scripture.Slides(passage, verses, o), GroupPalette.Plum, C(0x3b1220), C(0x1a1030));
        var item = new ServiceItem
        {
            Title = made.Title, Kind = made.Kind, Section = section, Glyph = made.Glyph, Detail = made.Detail, Slides = made.Slides,
            Scripture = new ScriptureSource(passage, translation, verses.Min(v => v.Number), verses.Max(v => v.Number), o),
        };
        foreach (var sl in item.Slides) sl.Item = item;
        return item;
    }

    /// <summary>Rebuilds the flat slide list after the running order or an item's slides change. The live slide keeps its place.</summary>
    public void RebuildSlides()
    {
        var live = LiveSlide;
        var wanted = _liveWanted;
        if (wanted is null && live is not null)
        {
            int start = FirstOf(live.Item);
            wanted = new(live, Slides.GetRange(start, _liveSlide - start).Count(s => s == live), _liveSlide - start);
        }
        Slides.Clear();
        Slides.AddRange(Items.SelectMany(SongEdit.Playing));
        if (wanted is not null) KeepLive(wanted, live is not null);
        ServiceChanged?.Invoke();
        RaiseOutput();
    }

    /// <summary>
    /// Keeps the screen on the live slide after an edit, on the same repeat of it. If an edit removed the slide (typing in
    /// Reflow can) or the new arrangement leaves it out, the screen shows the slide now at its place in the same item, so
    /// the output does not go blank.
    /// </summary>
    void KeepLive(LivePlace wanted, bool wasOn)
    {
        var at = Enumerable.Range(0, Slides.Count).Where(i => Slides[i] == wanted.Slide).ToList();
        if (at.Count > 0) { _liveSlide = at[Math.Min(wanted.Nth, at.Count - 1)]; _liveWanted = null; return; }
        if (!wasOn) return;
        _liveWanted = wanted;
        int start = FirstOf(wanted.Slide.Item);
        _liveSlide = start < 0 ? -1 : start + Math.Min(wanted.At, Slides.Count(s => s.Item == wanted.Slide.Item) - 1);
    }

    static string VerseCount(int n) => n == 1 ? "1 verse" : $"{n} verses";


    public void Tick() => EngineTick(DateTime.Now);

    public static readonly string[] Scenarios = ["Sunday worship", "Nothing on air", "Many screens", "Long names"];

    /// <summary>Loads dummy data. Scenarios stress the design: empty, crowded and long text.</summary>
    public void Load(string scenario)
    {
        Scenario = scenario;
        Trash.Clear();
        bool longNames = scenario == "Long names";
        LoadService(longNames);

        Layers.Clear();
        Layers.Add(new Layer { Key = "msg", Kind = LayerKind.Messages, Name = "Messages", Glyph = "\uE8BD", Shortcut = "F6", Content = longNames ? "Welcome! Grab a coffee in the lobby and say hello to someone new today" : "Welcome guests", IsOn = true });
        Layers.Add(new Layer { Key = "props", Kind = LayerKind.Props, Name = "Props", Glyph = "\uECA5", Shortcut = "F4", Content = "Lower-third logo", IsOn = true });
        Layers.Add(new Layer { Key = "ann", Kind = LayerKind.Announcements, Name = "Announcements", Glyph = "\uE789", Shortcut = "F7", Content = "Welcome bumper", IsOn = false });
        Layers.Add(new Layer { Key = "slide", Kind = LayerKind.Slide, Name = "Slide", Glyph = "\uE8A5", Shortcut = "F2", Content = $"{Slides[9].Item.Title} · {Slides[9].Group}", IsOn = true });
        Layers.Add(new Layer { Key = "media", Kind = LayerKind.Media, Name = "Media", Glyph = "\uE714", Shortcut = "F3", Content = longNames ? "Worship loop – slow blue particles with light leaks (4K, 60 fps)" : "Worship loop (blue)", IsOn = true });
        Layers.Add(new Layer { Key = "audio", Kind = LayerKind.Audio, Name = "Audio", Glyph = "\uEC4F", Shortcut = "F5", Content = "Gratitude · Brandon Lake", IsOn = true, IsVisual = false });
        ClearGroups.Clear();
        foreach (var g in Data.ClearGroups.Seed(Layers)) ClearGroups.Add(g);
        NotifyClearGroups();

        foreach (var sc in Screens) sc.PropertyChanged -= OnScreenChanged;
        Screens.Clear();
        Screens.Add(new Screen { Key = "main", Name = longNames ? "Main sanctuary projectors (left and right)" : "Main projectors", Group = ScreenGroup.Audience, Device = "Display 2 · 1920×1080", Look = "Full" });
        Screens.Add(new Screen { Key = "lobby", Name = longNames ? "Lobby and overflow room TVs" : "Lobby", Group = ScreenGroup.Audience, Connection = ScreenConnection.Virtual, Device = "NDI · 1280×720", Look = "Lyrics only", IsEnabled = false });
        Screens.Add(new Screen { Key = "stage", Name = "Stage monitor", Group = ScreenGroup.Stage, Device = "Display 3 · 1920×1080", Look = "Band" });
        if (scenario == "Many screens")
        {
            Screens.Add(new Screen { Key = "stream", Name = "Livestream", Group = ScreenGroup.Audience, Connection = ScreenConnection.Virtual, Device = "NDI · 1920×1080", Look = "Lower third" });
            Screens.Add(new Screen { Key = "kids", Name = "Kids wing", Group = ScreenGroup.Audience, Connection = ScreenConnection.Virtual, Device = "NDI · 1280×720", Look = "Full", IsEnabled = false });
            Screens.Add(new Screen { Key = "conf", Name = "Confidence", Group = ScreenGroup.Stage, Device = "Display 4 · 1920×1080", Look = "Pastor" });
        }
        foreach (var sc in Screens) sc.PropertyChanged += OnScreenChanged;
        _preview = Screens[0];
        if (scenario == "Nothing on air") foreach (var sc in ScreensIn(ScreenGroup.Stage)) sc.IsEnabled = false;

        Transport.Clear();
        Transport.Add(new TransportSource { LayerKey = "media", Name = "Media", Glyph = "\uE714", Title = "Worship loop (blue)", Duration = 45, Position = 17, IsPlaying = true, IsLooping = true, CueOrder = 1 });
        Transport.Add(new TransportSource { LayerKey = "ann", Name = "Announcements", Glyph = "\uE789", Title = "Welcome bumper", Duration = 32, Position = 9, IsPlaying = true, CueOrder = 2 });
        Transport.Add(new TransportSource { LayerKey = "audio", Name = "Audio", Glyph = "\uEC4F", Title = longNames ? "Gratitude (Live from Passion 2026) – Brandon Lake" : "Gratitude", Duration = 291, Position = 134, IsPlaying = true, CueOrder = 3 });
        _cueOrder = 3;
        _cues.Clear();
        _cues["media"] = new LayerCue(L("media").Content, MediaKind.Video, 45, true, TintA: C(0x4a2a14), TintB: C(0x21152b));
        _cues["ann"] = new LayerCue("Welcome bumper", MediaKind.Video, 32);
        _cues["audio"] = new LayerCue(L("audio").Content, MediaKind.Audio, 291);
        LastCued = null;

        if (scenario == "Nothing on air") foreach (var l in Layers) l.IsOn = false;
        if (scenario == "Many screens") L("ann").IsOn = true;

        LoadEngine(scenario);
        MarkLiveItem();
        _lastClear = null;
        _dimmed.Clear(); _dimOwner = null;
        Raise(nameof(CanUndo));
        Raise(nameof(PreviewScreen));
        Raise(nameof(LiveSlideIndex));
        Raise(nameof(AudienceOn));
        Raise(nameof(StageOn));
        ServiceChanged?.Invoke();
        RaiseOutput();
    }

    void OnScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Screen.IsEnabled)) { Raise(nameof(AudienceOn)); Raise(nameof(StageOn)); }
        RaiseOutput();
    }

    /// <summary>
    /// The running order. Lyrics are public-domain hymns and scripture (KJV), so the dummy data
    /// carries no licensed text.
    /// </summary>
    void LoadService(bool longNames)
    {
        Color blue = GroupPalette.Blue, amber = GroupPalette.Ochre, green = GroupPalette.Sage, purple = GroupPalette.Violet, slate = GroupPalette.Slate, teal = GroupPalette.Teal, rose = GroupPalette.Plum;
        Service.Clear();
        Service.Add(new("Pre-service",
        [
            Media("Countdown loop", "Pre-service", "\uE916", "5:00", "Video · ends on logo", false, C(0x1d2b53), C(0x0f172a),
                new(MediaKind.Video, "Countdown_5min.mp4", "5:00", "Media/Countdown_5min.jpg")),
            Make("Welcome announcements", ItemKind.Presentation, "Pre-service", "", "6 slides",
                [("Welcome", "Welcome to\nNorth City Bible Fellowship"), ("Christmas Eve", "Christmas Eve candlelight\nDecember 24 · 6 pm"), ("Kids", "Kids check-in opens at 8:40\nin the west wing"),
                 ("Serve", "Serve team sign-ups\nin the lobby after service"), ("Giving", "Give online\nScan the QR or text GIVE"), ("Next steps", "Next steps class\nSunday, January 11")], teal, C(0x0f3b3a), C(0x102a43)),
        ]));
        Service.Add(new("Worship",
        [
            Make(longNames ? "Amazing Grace (traditional hymn, four verses with ending)" : "Amazing Grace", ItemKind.Song, "Worship", "Default", "Default",
                [("Verse 1", "Amazing grace, how sweet the sound\nThat saved a wretch like me"), ("Verse 1", "I once was lost, but now am found\nWas blind, but now I see"),
                 ("Verse 2", "'Twas grace that taught my heart to fear\nAnd grace my fears relieved"), ("Verse 2", "How precious did that grace appear\nThe hour I first believed"),
                 ("Verse 3", "Through many dangers, toils and snares\nI have already come"), ("Verse 3", longNames ? "'Tis grace hath brought me safe thus far\nAnd grace will lead me home\nAnd grace will lead me home" : "'Tis grace hath brought me safe thus far\nAnd grace will lead me home"),
                 ("Ending", "The earth shall soon dissolve like snow\nThe sun forbear to shine"), ("Ending", "But God, who called me here below\nWill be forever mine")],
                null, default, default, [blue, blue, green, green, amber, amber, purple, purple]),
            Make("It Is Well with My Soul", ItemKind.Song, "Worship", "Short", "Short",
                [("Verse 1", "When peace like a river attendeth my way\nWhen sorrows like sea billows roll"), ("Verse 1", "Whatever my lot, Thou hast taught me to say\nIt is well, it is well with my soul"),
                 ("Chorus", "It is well with my soul\nIt is well, it is well with my soul"),
                 ("Verse 2", "Though Satan should buffet, though trials should come\nLet this blest assurance control"), ("Verse 2", "That Christ has regarded my helpless estate\nAnd hath shed His own blood for my soul"),
                 ("Chorus", "It is well with my soul\nIt is well, it is well with my soul")],
                null, default, default, [blue, blue, amber, green, green, amber]),
            Make("Holy, Holy, Holy", ItemKind.Song, "Worship", "Default", "Default",
                [("Verse 1", "Holy, holy, holy! Lord God Almighty!\nEarly in the morning our song shall rise to Thee"), ("Verse 1", "Holy, holy, holy! Merciful and mighty!\nGod in three Persons, blessed Trinity!"),
                 ("Verse 2", "Holy, holy, holy! All the saints adore Thee\nCasting down their golden crowns around the glassy sea"), ("Verse 2", "Cherubim and seraphim falling down before Thee\nWhich wert, and art, and evermore shalt be")],
                null, default, default, [blue, blue, green, green]),
        ]));
        Service.Add(new("Message",
        [
            Make("John 3:16–21 (KJV)", ItemKind.Scripture, "Message", "", "6 verses",
                [("John 3:16", "For God so loved the world, that he gave his only begotten Son, that whosoever believeth in him should not perish"), ("John 3:17", "For God sent not his Son into the world to condemn the world; but that the world through him might be saved."),
                 ("John 3:18", "He that believeth on him is not condemned: but he that believeth not is condemned already"), ("John 3:19", "And this is the condemnation, that light is come into the world, and men loved darkness rather than light"),
                 ("John 3:20", "For every one that doeth evil hateth the light, neither cometh to the light"), ("John 3:21", "But he that doeth truth cometh to the light, that his deeds may be made manifest")], rose, C(0x3b1220), C(0x1a1030)),
            Make("Sermon: Grace Upon Grace", ItemKind.Presentation, "Message", "", "6 slides",
                [("Title", "Grace Upon Grace"), ("Text", "John 1:16"), ("Point 1", "1. Grace finds us"), ("Point 2", "2. Grace frees us"), ("Point 3", "3. Grace forms us"), ("Close", "Grace upon grace,\nevery day")], slate, C(0x1f2937), C(0x0b1220)),
            Media("Baptism video", "Message", "\uE714", "3:42", "Video · file missing", true, C(0x123b33), C(0x1b2238),
                new(MediaKind.Video, "Baptism_Stories.mp4", "3:42")),
        ]));
        Service.Add(new("Response",
        [
            Make("Doxology", ItemKind.Song, "Response", "Default", "Default",
                [("Verse", "Praise God, from whom all blessings flow\nPraise Him, all creatures here below"), ("Verse", "Praise Him above, ye heavenly host\nPraise Father, Son, and Holy Ghost")], blue, C(0x1d2b53), C(0x3b1f4f)),
        ]));
        // Media actions, as a song often starts its background loop on its first slide. Dummy stills drawn for this app.
        Act("Amazing Grace", 1, new(MediaKind.Video, "Clouds_Loop.mp4", "0:30", "Media/Clouds_Loop.jpg"));
        Act("It Is Well with My Soul", 1, new(MediaKind.Image, "Mountain_Dusk.jpg", "", "Media/Mountain_Dusk.jpg"));
        Act("Holy, Holy, Holy", 1, new(MediaKind.Video, "Bokeh_Lights_Loop.mp4", "0:45", "Media/Bokeh_Lights_Loop.jpg"));
        Act("Doxology", 1, new(MediaKind.Audio, "Doxology_Intro.wav", "0:12"));
        // Slide actions: the sermon's first slide starts its timer, shows the title bar and tells the band.
        Do("Sermon: Grace Upon Grace", 1, new TimerStep { Timer = "Sermon", Op = TimerOp.Restart });
        Do("Sermon: Grace Upon Grace", 1, new PropStep { Prop = "Sermon title bar" });
        Do("Sermon: Grace Upon Grace", 1, new StageMessageStep { Text = "Pastor is up" });
        Do("Welcome announcements", 1, new MessageStep { Message = "Welcome guests", Show = true });
        Note("Amazing Grace", 1, "Band starts alone; lyrics on the first sung word");
        Note("It Is Well with My Soul", 3, "After verse 2, repeat the chorus twice, then hold");
        Note("Sermon: Grace Upon Grace", 1, "Pastor walks up after the last song");
        Note("Sermon: Grace Upon Grace", 5, "Hold until the pastor says \"forms us\"");
        Note("Doxology", 1, "Congregation stands");
        // GPU shader backgrounds: drawn live behind the words, no video file needed.
        Shade("Doxology", "Light rays");
        Shade("Welcome announcements", "Waves");
        Slides.Clear();
        Slides.AddRange(Items.SelectMany(SongEdit.Playing));
        _liveWanted = null;
        foreach (var themed in Items) themed.Theme = themed.Kind switch { ItemKind.Song => "Worship/Lyrics full", ItemKind.Scripture => "Worship/Scripture", _ => "" };
        _liveSlide = 9;
    }

    void Act(string titleStart, int number, SlideMedia media)
    {
        if (Items.FirstOrDefault(i => i.Title.StartsWith(titleStart)) is { } item && number <= item.Slides.Count) item.Slides[number - 1].Media = media;
    }

    void Do<T>(string titleStart, int number, T action) where T : MacroStep, ISlideAction
    {
        if (Items.FirstOrDefault(i => i.Title.StartsWith(titleStart)) is { } item && number <= item.Slides.Count) item.Slides[number - 1].Actions.Add(action);
    }
    void Shade(string titleStart, string shader)
    {
        if (Items.FirstOrDefault(i => i.Title.StartsWith(titleStart)) is { } item) foreach (var sl in item.Slides) sl.Shader = shader;
    }

    void Note(string titleStart, int number, string text)
    {
        if (Items.FirstOrDefault(i => i.Title.StartsWith(titleStart)) is { } item && number <= item.Slides.Count) item.Slides[number - 1].Notes = text;
    }

    /// <summary>Builds an item and its slides. Songs color each slide by its group.</summary>
    static ServiceItem Make(string title, ItemKind kind, string section, string arrangement, string detail, (string group, string text)[] slides,
        Color? color, Color a, Color b, Color[]? groupColors = null)
    {
        var item = new ServiceItem
        {
            Title = title, Kind = kind, Section = section, Arrangement = arrangement, Detail = detail,
            Glyph = kind switch { ItemKind.Song => "\uEC4F", ItemKind.Scripture => "\uE82D", _ => "\uE8A5" },
        };
        for (int i = 0; i < slides.Length; i++)
        {
            var c = groupColors?[i] ?? color ?? GroupPalette.Slate;
            var (ba, bb) = groupColors is null ? (a, b) : Bg(c);
            item.Slides.Add(new Slide { Item = item, Number = i + 1, Group = slides[i].group, Text = slides[i].text, GroupColor = c, BgA = ba, BgB = bb,
                IsTransparent = kind is ItemKind.Song or ItemKind.Scripture });
        }
        if (item.IsSong) SongEdit.EnsureArrangements(item);
        return item;
    }

    static ServiceItem Media(string title, string section, string glyph, string length, string detail, bool missing, Color a, Color b, SlideMedia media)
    {
        var item = new ServiceItem { Title = title, Kind = ItemKind.Media, Section = section, Glyph = glyph, Detail = missing ? "Missing" : length, IsMissing = missing };
        item.Slides.Add(new Slide { Item = item, Number = 1, Group = detail, Text = "", GroupColor = GroupPalette.Slate, BgA = a, BgB = b, IsMedia = true, Length = length,
            IsTransparent = true, Media = missing ? media with { Picture = "" } : media });
        return item;
    }

    static (Color, Color) Bg(Color c) => (Color.FromArgb(255, (byte)(c.R * 0.3), (byte)(c.G * 0.3), (byte)(c.B * 0.35)), Color.FromArgb(255, 0x1b, 0x16, 0x2b));

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}

/// <summary>
/// The fixed slide group colors. They never change at run time, so a group looks the same on every PC.
/// Each is muted (saturation about 40%, mid value), while a Windows accent and the live red are vivid:
/// a selection or live outline then stands apart from any card by saturation, whatever its hue.
/// No group uses red, so the live outline never matches a card.
/// </summary>
static class GroupPalette
{
    public static readonly Color Blue = C(0x5476a8), Ochre = C(0xa08445), Sage = C(0x4f8a6c), Violet = C(0x7b67a3),
        Teal = C(0x468a8a), Plum = C(0x8a5f86), Slate = C(0x66707e);

    /// <summary>The color for a group name, the same in every song: verses in order, then chorus and ending.</summary>
    public static Color For(string group) => group switch
    {
        "Verse 1" or "Verse" => Blue,
        "Verse 2" => Sage,
        "Verse 3" => Teal,
        "Verse 4" => Plum,
        "Chorus" => Ochre,
        "Ending" => Violet,
        _ => Slate,
    };

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
