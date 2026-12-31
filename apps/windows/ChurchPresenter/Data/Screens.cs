using System.Text.Json.Serialization;
using ChurchPresenter.Controls;

namespace ChurchPresenter.Data;

/// <summary>
/// The two output groups. The title bar toggles a whole group; each screen in it can also be turned off.
/// A screen sends only while its group and the screen itself are both on.
/// </summary>
public enum ScreenGroup { Audience, Stage }

public enum GroupPower { Off, Some, All }

/// <summary>A full-screen picture on a display, or a window to rehearse with. NDI becomes one more kind.</summary>
public enum OutputKind { Display, Window }

/// <summary>
/// What an output gives a video mixer that puts the layers over a picture of its own. None: the normal picture. Fill: the layers on
/// black, without the background of the screen. Key: white where the layers are, and gray where they are partly clear. A mixer
/// needs both, so a screen has one output with the fill and one with the key.
/// </summary>
public enum OutputKey { None, Fill, Key }

/// <summary>
/// One place where a screen shows. Display is the identity of the display (see <see cref="Data.Display.Id"/>), and DisplayName is
/// what it was called, so the app can name a display that is not connected. Bits are the bits of each color that the app sends: 8, or 10
/// for soft fades and gradients on a display that can show them. DelayMs shows each picture that much later, so a fast display waits
/// for a camera picture or a slower display beside it.
/// </summary>
public sealed record ScreenOutput(Guid Id, OutputKind Kind, string Display = "", string DisplayName = "", CornerPin? Corners = null, OutputColor? Color = null, double Shape = 0, int Bits = 8,
    [property: SkipUsual(OutputKey.None)] OutputKey Key = OutputKey.None, [property: SkipUsual(0)] int DelayMs = 0)
{
    public static readonly int[] Depths = [8, 10];
    /// <summary>The app keeps all pictures of this time on the graphics card: 30 at 60 in a second, or 250 MB for Full HD.</summary>
    public const int MaxDelay = 500;
    /// <summary>The display now; null when it is not connected, and for a window.</summary>
    [JsonIgnore] public Display? Connected => Kind == OutputKind.Display ? Displays.Find(Display) : null;
    [JsonIgnore] public bool IsMissing => Kind == OutputKind.Display && Connected is null;
    [JsonIgnore] public string ShortName => Kind == OutputKind.Window ? "Window" : Connected is { } d ? $"Display {d.Number}" : DisplayName;
    [JsonIgnore] public string Label => Kind == OutputKind.Window ? "Window" : Connected?.Label ?? DisplayName;
}

/// <summary>
/// What one audience or part of the stage sees: a layer set or a stage layout, and the outputs that show it. The name and the look
/// belong to the show; the outputs belong to this computer, so the library keeps the two apart.
/// </summary>
public sealed class Screen : Observable
{
    /// <summary>Never changes. Looks, macros and the history find a screen by it.</summary>
    public string Key { get; init; } = "";
    string _name = "";
    /// <summary>Change it with <see cref="LiveState.RenameScreen"/>.</summary>
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(Summary)); } }
    /// <summary>The names it had. A macro or a script can still have one of them.</summary>
    public List<string> OldNames { get; init; } = [];
    public ScreenGroup Group { get; init; }

    IReadOnlyList<ScreenOutput> _outputs = Array.Empty<ScreenOutput>();
    /// <summary>Change it with <see cref="LiveState.SetOutputs"/>, which keeps one screen on each display.</summary>
    public IReadOnlyList<ScreenOutput> Outputs { get => _outputs; set { if (Set(ref _outputs, value.Select(WithShape).ToList())) Raise(nameof(Summary)); } }
    /// <summary>An output keeps the shape of its display, so a wall stays the same when that display goes away.</summary>
    ScreenOutput WithShape(ScreenOutput o) => o.Connected is { Bounds: { Height: > 0 } b } ? o with { Shape = (double)b.Width / b.Height }
        : o.Shape > 0 ? o : o with { Shape = _outputs.FirstOrDefault(x => x.Id == o.Id && x.Display == o.Display)?.Shape ?? 0 };
    /// <summary>The names of its displays that are not connected.</summary>
    public string MissingDisplays => string.Join(" and ", Outputs.Where(o => o.IsMissing).Select(o => o.DisplayName));
    /// <summary>"Display 2 · PA329CRV · 3840×2160", or that the picture is only in the app.</summary>
    public string Device => Outputs.Count == 0 ? "No output" : string.Join(", ", Outputs.Select(o => o.IsMissing ? $"{o.DisplayName} (not connected)" : o.Label));

    Arrangement _arrangement = new();
    /// <summary>How the displays share the picture. It belongs to this computer, as the outputs do.</summary>
    public Arrangement Arrangement { get => _arrangement; set => Set(ref _arrangement, value); }
    /// <summary>The displays make one large picture now.</summary>
    public bool IsWall => Arrangement.IsWide && Outputs.Count(o => o.Kind == OutputKind.Display) > 1;

    string _background = "#000000";
    /// <summary>The color behind every layer of an audience screen, for example green for a video switcher. #RRGGBB.</summary>
    public string Background { get => _background; set => Set(ref _background, value); }

    /// <summary>The shape of the whole picture: of the wall, or of the first display. A screen without a display is 16:9.</summary>
    public double Shape => IsWall ? Slice(Outputs.First(o => o.Kind == OutputKind.Display)).Shape : ShapeOf(Outputs.FirstOrDefault(o => o.Connected is not null) ?? Outputs.FirstOrDefault());

    internal static double ShapeOf(ScreenOutput? o) => o?.Connected is { Bounds: { Height: > 0 } b } ? (double)b.Width / b.Height : o?.Shape > 0 ? o.Shape : PictureSlice.Normal;

    /// <summary>
    /// The part of the picture on this display. A display that is not connected keeps its place and its shape, so the others do not
    /// move. Each display is as high as its row, and a row that is less wide than the widest one is in the middle.
    /// </summary>
    public PictureSlice Slice(ScreenOutput output)
    {
        if (!IsWall || output.Kind != OutputKind.Display) return new(output.Kind == OutputKind.Window ? Shape : ShapeOf(output));
        var displays = Outputs.Where(o => o.Kind == OutputKind.Display).ToList();
        var shapes = displays.Select(ShapeOf).ToList();
        double overlap = Arrangement.Overlap * shapes.Min(), down = Arrangement.Overlap;
        var (row, at) = PlaceOf(output);
        var rows = new List<List<double>>();
        foreach (int count in Arrangement.Split(shapes.Count)) rows.Add(shapes.Skip(rows.Sum(r => r.Count)).Take(count).ToList());
        double Wide(List<double> r) => r.Sum() - (r.Count - 1) * overlap;
        double wide = rows.Max(Wide), high = rows.Count - (rows.Count - 1) * down;
        return new(wide / high, (wide - Wide(rows[row])) / 2 + rows[row].Take(at).Sum() - at * overlap, at > 0 ? overlap : 0, at < rows[row].Count - 1 ? overlap : 0,
            row * (1 - down), row > 0 ? down : 0, row < rows.Count - 1 ? down : 0, high);
    }

    /// <summary>The row of this display on the wall, and its place in that row, both from 0. Requires: it is a display of this screen.</summary>
    public (int Row, int At) PlaceOf(ScreenOutput output)
    {
        int at = Outputs.Where(o => o.Kind == OutputKind.Display).ToList().FindIndex(o => o.Id == output.Id), row = 0;
        foreach (int count in Arrangement.Split(Outputs.Count(o => o.Kind == OutputKind.Display)))
        {
            if (at < count) break;
            at -= count;
            row++;
        }
        return (row, at);
    }

    /// <summary>
    /// The outputs and the number of rows as the displays stand in Windows: row by row, each from left to right. Displays that do not
    /// make even rows there are one row.
    /// </summary>
    public (List<ScreenOutput> Outputs, int Rows) AsTheyStand()
    {
        var here = Outputs.Where(o => o is { Kind: OutputKind.Display, Connected: not null }).OrderBy(o => o.Connected!.Bounds.Y).ToList();
        var rows = new List<List<ScreenOutput>>();
        foreach (var o in here)
            // A display is in a row when its middle is beside the first display of that row.
            if (rows.LastOrDefault() is { } last && o.Connected!.Bounds is var b && last[0].Connected!.Bounds is var f && b.Y + b.Height / 2 < f.Y + f.Height) last.Add(o);
            else rows.Add([o]);
        bool isEven = rows.Count is > 1 and <= Arrangement.MaxRows && here.Count == Outputs.Count(o => o.Kind == OutputKind.Display)
            && rows.Select(r => r.Count).SequenceEqual(new Arrangement(Rows: rows.Count).Split(here.Count));
        if (!isEven) return (Outputs.OrderBy(o => o.Connected?.Bounds.X ?? int.MaxValue).ToList(), 1);
        return ([.. rows.SelectMany(r => r.OrderBy(o => o.Connected!.Bounds.X)), .. Outputs.Except(here)], rows.Count);
    }

    string _look = "";
    /// <summary>Audience screens: the layer set. Stage screens: the stage layout. A macro can change it live.</summary>
    // A ComboBox sends null while its list loads; a screen always has a look, so that value is ignored.
    public string Look { get => _look; set { if (!string.IsNullOrEmpty(value) && Set(ref _look, value)) { Raise(nameof(LookLabel)); Raise(nameof(Summary)); LiveState.Current?.NotifyOutput(); } } }
    /// <summary>The layers this screen's look leaves out. Stage screens draw their own layout, so they hide none.</summary>
    public string[] Hides => Group == ScreenGroup.Stage ? [] : LookCatalog.Hides(Look);
    bool _enabled = true;
    public bool IsEnabled { get => _enabled; set => Set(ref _enabled, value); }
    public string Glyph => Group == ScreenGroup.Stage ? "\uE7F8" : "\uE7F4";
    // "Look" names the preset for all audience screens (see LookPresets); one screen's choice is its layer set.
    public string LookLabel => Group == ScreenGroup.Stage ? $"Layout: {Look}" : $"Layers: {Look}";
    public string Summary => $"{Device} · {LookLabel}";
    public string LookHeader => Group == ScreenGroup.Stage ? "Stage layout" : "Layers";
    public string LookDescription => Group == ScreenGroup.Stage ? "What the stage sees: current and next slide, clock, timers" : "Which layers this screen shows";
    public string[] LookOptions => Group == ScreenGroup.Stage ? StageLayout.All.Select(l => l.Name).ToArray() : LookCatalog.All.Select(l => l.Name).ToArray();

    /// <summary>A display came or went, so the texts about the outputs changed.</summary>
    internal void NotifyDevice() { Raise(nameof(Device)); Raise(nameof(Summary)); }
}

/// <summary>A screen as the library and an agent write it. Without a key it is a new screen.</summary>
public sealed record ScreenState(string? Key, string Name, ScreenGroup Group, string Look, bool Enabled, string[]? OldNames, ScreenOutput[] Outputs, Arrangement? Arrangement = null, string Background = "#000000");

public sealed partial class LiveState
{
    /// <summary>False: every screen is off when the app starts, whatever it was before.</summary>
    public bool ScreensOnAtStart { get; set; } = true;

    /// <summary>The screen with this key or name. A name that a screen had before finds it too, unless another screen has that name now.</summary>
    public Screen? FindScreen(string keyOrName)
    {
        bool Is(string s) => string.Equals(s, keyOrName, StringComparison.OrdinalIgnoreCase);
        return Screens.FirstOrDefault(s => s.Key == keyOrName) ?? Screens.FirstOrDefault(s => Is(s.Name)) ?? Screens.FirstOrDefault(s => s.OldNames.Any(Is)) ?? Screens.FirstOrDefault(s => Is(s.Key));
    }

    /// <summary>Each screen that is on, and has a display that is not connected.</summary>
    public IEnumerable<Screen> ScreensWithoutDisplay => Screens.Where(s => s.IsEnabled && s.Outputs.Any(o => o.IsMissing));

    internal static string FreeScreenKey() => $"s{Guid.NewGuid():N}"[..9];

    /// <summary>The screens as they are now, for the library and for undo.</summary>
    public ScreenState[] ScreenStates => [.. Screens.Select(s => new ScreenState(s.Key, s.Name, s.Group, s.Look, s.IsEnabled, [.. s.OldNames], [.. s.Outputs], s.Arrangement, s.Background))];

    /// <summary>
    /// Makes the screens exactly these, in this order. Requires: at least one screen; a key that exists keeps its group. Ensures: a
    /// screen that stays is the same object, so the preview, the history and open pages keep it.
    /// </summary>
    public void SetScreens(ScreenState[] next)
    {
        var keep = Screens.ToList();
        var list = next.Select(n =>
        {
            var s = keep.FirstOrDefault(x => x.Key == n.Key) ?? new Screen { Key = n.Key ?? FreeScreenKey(), Group = n.Group };
            if (n.OldNames is not null) { s.OldNames.Clear(); s.OldNames.AddRange(n.OldNames); }
            // The picture is ready before the screen goes on.
            (s.Name, s.Look, s.Outputs, s.Arrangement, s.Background) = (n.Name, n.Look, n.Outputs, n.Arrangement ?? new(), n.Background);
            s.IsEnabled = n.Enabled;
            return s;
        }).ToList();
        foreach (var s in keep) s.PropertyChanged -= OnScreenChanged;
        for (int i = Screens.Count - 1; i >= 0; i--) if (!list.Contains(Screens[i])) Screens.RemoveAt(i);
        for (int i = 0; i < list.Count; i++)
        {
            int at = Screens.IndexOf(list[i]);
            if (at < 0) Screens.Insert(i, list[i]); else if (at != i) Screens.Move(at, i);
        }
        foreach (var s in Screens) s.PropertyChanged += OnScreenChanged;
        AfterScreens();
    }

    void AfterScreens()
    {
        if (!Screens.Contains(_preview!)) { _preview = Screens[0]; Raise(nameof(PreviewScreen)); }
        Raise(nameof(AudienceOn)); Raise(nameof(StageOn));
        RaiseOutput();
    }

    /// <summary>Adds a screen that is on, with the first layer set or stage layout.</summary>
    public Screen AddScreen(ScreenGroup group)
    {
        var name = group == ScreenGroup.Stage ? "Stage" : "Audience";
        var s = new Screen
        {
            Key = FreeScreenKey(), Group = group, Name = Library.FreeName(name, Screens.Select(x => x.Name)),
            Look = (group == ScreenGroup.Stage ? StageLayout.All.FirstOrDefault()?.Name : LookCatalog.All.FirstOrDefault()?.Name) ?? "",
        };
        s.PropertyChanged += OnScreenChanged;
        // Undo closes its outputs. Redo brings it back dark, because another screen can have its display then.
        UndoStack.Edit.Do($"New screen {s.Name}", () => { if (!Screens.Contains(s)) Screens.Add(s); AfterScreens(); }, () => { if (Screens.Count < 2 || !Screens.Remove(s)) return; (s.IsEnabled, s.Outputs) = (false, []); AfterScreens(); });
        return s;
    }

    /// <summary>Removes a screen and closes its outputs. Ctrl+Z puts it back. The last screen stays, because the preview always shows one.</summary>
    public bool RemoveScreen(Screen s)
    {
        int at = Screens.IndexOf(s);
        if (at < 0 || Screens.Count == 1) return false;
        Screens.RemoveAt(at);
        AfterScreens();
        Trash.Push("screens", $"screen {s.Name}", () =>
        {
            if (Screens.Contains(s)) return;
            // It comes back dark: another screen can have its display now, and a picture must not appear by an undo.
            s.IsEnabled = false;
            s.Name = Library.FreeName(s.Name, Screens.Select(x => x.Name));
            s.Outputs = s.Outputs.Where(o => o.Kind != OutputKind.Display || ScreenOn(o.Display) is null).ToList();
            Screens.Insert(Trash.At(at, Screens.Count), s);
            AfterScreens();
        });
        return true;
    }

    /// <summary>Gives a screen a name that no other one has. Returns the name it got.</summary>
    public string RenameScreen(Screen s, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == s.Name) return s.Name;
        var was = s.Name;
        void Put(string to)
        {
            to = Library.FreeName(to, Screens.Where(x => x != s).Select(x => x.Name));
            s.OldNames.Remove(to);
            if (!s.OldNames.Contains(s.Name)) s.OldNames.Add(s.Name);
            s.Name = to;
        }
        UndoStack.Edit.Do($"Rename {was}", () => Put(name), () => Put(was));
        return s.Name;
    }

    /// <summary>The screen that has this display, or null.</summary>
    public Screen? ScreenOn(string display) => Screens.FirstOrDefault(s => s.Outputs.Any(o => o.Kind == OutputKind.Display && o.Display == display));

    /// <summary>
    /// Sets where a screen shows. A display shows one screen, so another screen that had one of these displays loses it, and the
    /// operator is told.
    /// </summary>
    public void SetOutputs(Screen s, IEnumerable<ScreenOutput> outputs)
    {
        var next = outputs.ToList();
        foreach (var other in Screens.Where(x => x != s))
        {
            var taken = other.Outputs.Where(o => o.Kind == OutputKind.Display && next.Any(n => n.Kind == OutputKind.Display && n.Display == o.Display)).ToList();
            if (taken.Count == 0) continue;
            other.Outputs = other.Outputs.Except(taken).ToList();
            Announce($"{taken[0].Label} now shows {s.Name}, and not {other.Name}");
        }
        s.Outputs = next;
    }

    /// <summary>SetOutputs as one step that Ctrl+Z takes back. Another screen can lose a display by it, so the step holds the outputs of all screens.</summary>
    public void EditOutputs(string name, Screen s, IEnumerable<ScreenOutput> outputs)
    {
        var next = outputs.ToList();
        var before = Screens.Select(x => (Screen: x, x.Outputs)).ToList();
        UndoStack.Edit.Do(name, () => SetOutputs(s, next), () => { foreach (var (screen, had) in before) if (Screens.Contains(screen)) screen.Outputs = had; });
    }

    /// <summary>A display came, went or changed: every view and the output windows look again.</summary>
    internal void NotifyDisplays()
    {
        foreach (var s in Screens) s.NotifyDevice();
        RaiseOutput();
    }
}
