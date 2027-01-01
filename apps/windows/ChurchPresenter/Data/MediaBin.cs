using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>Content that the media bin shows as an item, beside the files: a background or a video input.</summary>
public interface IBinContent : IContent
{
    Guid? FolderId { get; set; }
    /// <summary>How it comes on; null for the transition of all media.</summary>
    Transition? Transition { get; set; }
    IReadOnlyList<FilterUse> Filters { get; set; }
}

/// <summary>
/// One item of the media or audio bin, as the lists show it. It mirrors a stored cue; <see cref="MediaBin"/> changes the
/// cue and then this, so the object stays the same while its card is on screen.
/// </summary>
public sealed class BinItem : Observable, ISelectable
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public bool IsAudio { get; init; }
    public string Name { get; set; } = "";
    /// <summary>The artist or another line under the name.</summary>
    public string Detail { get; set; } = "";
    public Guid? FolderId { get; set; }
    public MediaKind Kind { get; set; }
    /// <summary>What it does when it is over.</summary>
    public EndAction AtEnd { get; set; }
    public bool Loop => AtEnd == EndAction.Loop;
    /// <summary>It takes the words off the screens as it comes on; else it plays under them.</summary>
    public bool Foreground { get; set; }
    /// <summary>The part of the file that plays. End is 0 for the end of the file.</summary>
    public double Start { get; set; }
    public double End { get; set; }
    public double Volume { get; set; } = 1;
    public string Scale { get; set; } = "Fill";
    /// <summary>How fast a video plays: 0.5 is half as fast as the file, and its sound is then lower too.</summary>
    public double Speed { get; set; } = 1;
    public const double Slowest = 0.25, Fastest = 4;
    /// <summary>The picture is a mirror image, everywhere it shows.</summary>
    public Flip Flip { get; set; }
    /// <summary>The length of the file; 0 for an image or a live input.</summary>
    public double FileSeconds { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public long Bytes { get; set; }
    /// <summary>The live input it shows, such as "NDI · Camera 1"; empty for a file.</summary>
    public string Input { get; set; } = "";
    public bool IsMissing { get; set; }
    /// <summary>The full path of the file; empty when there is none.</summary>
    public string File { get; set; } = "";
    /// <summary>A still, as a file or an app asset (see <see cref="Controls.Pictures"/>); empty for none.</summary>
    public string Picture { get; set; } = "";
    public Color TintA { get; set; }
    public Color TintB { get; set; }
    /// <summary>How it comes on; null for the transition of all media.</summary>
    public Transition? Transition { get; set; }
    /// <summary>The filters on its picture, the first one first. The item looks like this everywhere: on a layer, on a slide and in the bin.</summary>
    public IReadOnlyList<FilterUse> Filters { get; set; } = [];
    /// <summary>The shader or the video input of the library that this shows; null for a file.</summary>
    public IBinContent? Content { get; init; }
    public Shader? Shader => Content as Shader;
    /// <summary>What the card draws as a picture: a shader, or a file with its filters. Null for the still of the file alone.</summary>
    public object? Look => (object?)Shader ?? (Input.Length > 0 || (Filters.Count > 0 || Flip != Flip.None) && !IsAudio ? this : null);

    bool _selected, _live;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    public bool IsLive { get => _live; set { if (Set(ref _live, value)) { Raise(nameof(LiveVisibility)); Raise(nameof(SpokenName)); } } }
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;

    public string Folder => Library.FolderName(FolderId);
    public string Layer => IsAudio ? "audio" : "media";
    /// <summary>The seconds of the file that play, and the time that they take on the screens at the speed of the item.</summary>
    public double PartSeconds => Kind == MediaKind.Image || FileSeconds <= 0 ? 0 : Math.Max(1, (End > Start ? Math.Min(End, FileSeconds) : FileSeconds) - Start);
    public double Seconds => PartSeconds / Speed;
    public string Length => Seconds <= 0 ? "" : Time(Seconds);
    public bool HasLength => Length.Length > 0;
    public static string Time(double s) => $"{(int)Math.Round(s) / 60}:{(int)Math.Round(s) % 60:00}";
    public string KindGlyph => IsAudio ? Loop ? "\uE8EE" : Seconds is > 0 and < 15 ? "\uE767" : "\uEC4F"
        : Shader is not null ? "\uE790" : Input.Length > 0 ? "\uE722" : Kind == MediaKind.Image ? "\uEB9F" : Loop ? "\uE8EE" : "\uE714";
    string Size => Height switch { 0 => "", >= 2160 => "4K", 1080 => "1080p", 720 => "720p", _ => $"{Width}×{Height}" };
    /// <summary>The line under the name in the media bin. A missing file says so there, in place of its size.</summary>
    public string Meta => Shader is not null ? "Shader" : Input.Length > 0 ? Input
        : string.Join(" · ", new[] { Kind == MediaKind.Image ? "Image" : Loop ? "Loop" : "Video", IsMissing ? "file missing" : IsUnreadable ? "cannot be read" : Size }.Where(x => x.Length > 0));
    public string Line => IsMissing ? "File missing" : IsUnreadable ? "Cannot be read" : Detail;
    /// <summary>The file is here, but Windows finds no picture and no sound in it: it is damaged, or it needs a codec.</summary>
    public bool IsUnreadable => Content is null && Input.Length == 0 && !IsMissing && File.Length > 0 && FileSeconds <= 0 && (IsAudio || Width == 0 && Picture.Length == 0);
    public Visibility MissingVisibility => IsMissing ? Visibility.Visible : Visibility.Collapsed;
    public string SpokenName => IsMissing ? $"{Name}, file missing" : IsUnreadable ? $"{Name}, cannot be read" : IsLive ? $"{Name}, {(IsAudio ? "playing" : "on screen")}" : Name;

    public Brush Fill => Picture.Length > 0 ? new ImageBrush { ImageSource = Controls.Pictures.Load(Picture, 360), Stretch = Stretch.UniformToFill } : new LinearGradientBrush
    {
        StartPoint = new(0, 0), EndPoint = new(1, 1),
        GradientStops = { new GradientStop { Color = TintA, Offset = 0 }, new GradientStop { Color = TintB, Offset = 1 } },
    };

    public LayerCue ToCue() => new(IsAudio && Detail.Length > 0 ? $"{Name} · {Detail}" : Name, Kind, Seconds, AtEnd,
        // The output shows an image itself, not its smaller still.
        Kind == MediaKind.Image && File.Length > 0 && !IsMissing ? File : Picture, Kind == MediaKind.Input ? Microsoft.UI.Colors.Black : TintA, Kind == MediaKind.Input ? Microsoft.UI.Colors.Black : TintB) { Source = Name, Scale = Scale, Foreground = Foreground, Transition = Transition };

    public void RaiseAll() => Raise("");
}

/// <summary>
/// The media and audio bins of the open library. Every change goes to the store first and then to the lists, so what the
/// lists show is what is saved.
/// </summary>
public static class MediaBin
{
    static readonly List<BinItem> _items = [];
    public static IReadOnlyList<BinItem> Items => _items;
    public static event Action? Changed;
    /// <summary>False in a design scenario, which has no files.</summary>
    public static bool CanChange => AppLibrary.IsOpen;
    static MediaStore Store => AppLibrary.Media ?? throw new InvalidOperationException("No library is open.");

    public static BinItem? Find(string name) => _items.FirstOrDefault(i => i.Name == name);

    /// <summary>Shows sample items that have no store.</summary>
    public static void Show(IEnumerable<BinItem> items) { _items.Clear(); _items.AddRange(items); Publish(); }

    /// <summary>Reads the bins again. Ensures: an item that is still there is the same object.</summary>
    public static void Reload()
    {
        var store = AppLibrary.Store!;
        var cues = store.Read(db => db.Cues.Where(c => c.DeletedAt == null).OrderBy(c => c.Order).ToList());
        var files = store.Read(db => db.Files.ToDictionary(f => f.Id));
        var known = _items.ToDictionary(i => i.Id);
        var content = _items.Where(i => i.Content is not null).ToList();
        _items.Clear();
        foreach (var c in cues)
        {
            var file = c.FileId is { } id ? files.GetValueOrDefault(id) : null;
            var i = known.GetValueOrDefault(c.Id) ?? new BinItem { Id = c.Id, IsAudio = c.IsAudio };
            Fill(i, c, file, store.Paths);
            _items.Add(i);
        }
        _items.AddRange(content);
        Publish();
    }

    /// <summary>Reads these items again, and the others that play the same files. Ensures: it does not look at the other files.</summary>
    static void Reload(IReadOnlyCollection<StoredCue> changed)
    {
        var store = AppLibrary.Store!;
        var ids = changed.Select(c => c.FileId).Distinct().ToList();
        var cues = store.Read(db => db.Cues.Where(c => c.DeletedAt == null && ids.Contains(c.FileId)).ToList()).UnionBy(changed, c => c.Id);
        var files = store.Read(db => db.Files.Where(f => ids.Contains(f.Id)).ToDictionary(f => f.Id));
        var known = _items.ToDictionary(i => i.Id);
        foreach (var c in cues)
        {
            if (!known.TryGetValue(c.Id, out var i)) { Reload(); return; }
            Fill(i, c, c.FileId is { } id ? files.GetValueOrDefault(id) : null, store.Paths);
        }
        Publish();
    }

    static void Fill(BinItem i, StoredCue c, StoredFile? file, LibraryPaths paths)
    {
        (i.Name, i.Detail, i.FolderId, i.AtEnd, i.Foreground, i.Start, i.End, i.Volume, i.Scale, i.Input) = (c.Name, c.Detail, c.FolderId, c.AtEnd, c.Foreground, c.StartSeconds, c.EndSeconds, c.Volume, c.Scale, c.Input);
        (i.Speed, i.Flip) = (Math.Clamp(c.Speed, BinItem.Slowest, BinItem.Fastest), c.Flip);
        i.Transition = Read<Transition>(c.Transition);
        i.Filters = Read<FilterUse[]>(c.Filters) ?? [];
        i.Kind = c.IsAudio ? MediaKind.Audio : file?.Type == MediaType.Image ? MediaKind.Image : MediaKind.Video;
        i.File = file is null ? "" : paths.Full(file.Path);
        i.IsMissing = c.Input.Length == 0 && !System.IO.File.Exists(i.File);
        (i.FileSeconds, i.Width, i.Height, i.Bytes) = file is null ? (0, 0, 0, 0) : (file.Seconds, file.Width, file.Height, file.Bytes);
        i.Picture = file is not null && MediaProbe.StillOf(paths, file.Sha256) is var still && System.IO.File.Exists(still) ? still : "";
        (i.TintA, i.TintB) = Tints(c.Id);
    }

    static T? Read<T>(string json) where T : class
    {
        try { return json.Length == 0 ? null : ContentJson.Read<T>(json); } catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>
    /// Shows the video inputs and the backgrounds of <see cref="ShaderCatalog"/> after the files. Call it after a change of one. Ensures:
    /// one that is still there has the same object.
    /// </summary>
    public static void ShowContent()
    {
        var known = _items.Where(i => i.Content is not null).ToDictionary(i => i.Content!);
        _items.RemoveAll(i => i.Content is not null);
        foreach (var v in VideoInputs.All)
        {
            var i = known.GetValueOrDefault(v) ?? new BinItem { Id = v.Id, Content = v, Kind = MediaKind.Input, TintA = Color.FromArgb(255, 0x26, 0x26, 0x26), TintB = Color.FromArgb(255, 0x0d, 0x0d, 0x0d) };
            (i.Name, i.Input, i.FolderId, i.Transition, i.Filters, i.Scale, i.Foreground) = (v.Name, v.Line, v.FolderId, v.Transition, v.Filters, v.Scale, v.Foreground);
            _items.Add(i);
        }
        foreach (var s in ShaderCatalog.Backgrounds)
        {
            var i = known.GetValueOrDefault(s) ?? new BinItem { Id = s.Id, Content = s, Kind = MediaKind.Shader };
            (i.Name, i.Detail, i.FolderId, i.Transition, i.Filters) = (s.Name, s.Note, s.FolderId, s.Transition, s.Filters);
            _items.Add(i);
        }
        Publish();
    }

    /// <summary>Two colors for an item with no still, the same every time.</summary>
    static (Color, Color) Tints(Guid id)
    {
        var b = id.ToByteArray();
        (byte, byte, byte)[] hues = [(0x4a, 0x2a, 0x14), (0x2c, 0x17, 0x47), (0x0e, 0x4a, 0x5c), (0x1e, 0x3a, 0x8a), (0x06, 0x5f, 0x46), (0x7c, 0x2d, 0x12), (0x33, 0x41, 0x55), (0x71, 0x3f, 0x12)];
        var (r, g, bl) = hues[b[15] % hues.Length];
        return (Color.FromArgb(255, r, g, bl), Color.FromArgb(255, (byte)(r / 3), (byte)(g / 3), (byte)(bl / 2 + 10)));
    }

    static void Publish()
    {
        SourceCatalog.Set(_items.Select(i => new SourceCatalog.Entry(i.Name, i.Layer, i.ToCue(), i.IsMissing, i.Folder, i.IsAudio ? i.Detail : i.Meta, i.Length)).ToList());
        ContentNames.Sync();
        foreach (var i in _items) i.RaiseAll();
        Changed?.Invoke();
    }

    // ---- Changes ----

    /// <summary>
    /// Copies files into the library and adds them to the bins. An audio file goes to the audio bin and another file to the
    /// media bin, whatever folder is open. Returns what was added and a line for each file that was not.
    /// </summary>
    public static async Task<(List<BinItem> Added, List<string> Failed)> ImportAsync(IReadOnlyList<string> files, Guid? mediaFolder, Guid? audioFolder, Action<int, double>? progress = null, CancellationToken cancel = default)
    {
        var store = Store;
        var paths = AppLibrary.Store!.Paths;
        var ids = new List<Guid>();
        var taken = ContentTaken.ToList();
        var defaults = MediaSettings.Current;
        var failed = new List<string>();
        for (int n = 0; n < files.Count && !cancel.IsCancellationRequested; n++)
        {
            var file = files[n];
            int at = n;
            var report = new Progress<double>(p => progress?.Invoke(at, p));
            bool audio = MediaStore.Types.GetValueOrDefault(Path.GetExtension(file)) == MediaType.Audio;
            try
            {
                var cue = await Task.Run(() =>
                {
                    MediaTags tags = new();
                    return store.Import(file, audio ? audioFolder : mediaFolder, Library.FreeName(Path.GetFileNameWithoutExtension(file), taken), probe: f => MediaProbe.Read(f, paths, out tags), setUp: c =>
                    {
                        c.Detail = tags.Artist;
                        defaults.Apply(c, MediaStore.Types.GetValueOrDefault(Path.GetExtension(file)));
                    }, progress: report, cancel: cancel);
                }, cancel);
                ids.Add(cue.Id);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception e) when (AppLibrary.IsDiskError(e)) { failed.Add($"{Path.GetFileName(file)}: {(e.InnerException ?? e).Message}"); }
        }
        if (IsShown(store)) Reload();
        return (_items.Where(i => ids.Contains(i.Id)).ToList(), failed);
    }

    /// <summary>Renames an item; everything that uses it follows. Returns the name it got: a name in use gets a number.</summary>
    public static string Rename(BinItem item, string name)
    {
        if (name.Trim().Length == 0 || name.Trim() == item.Name) return item.Name;
        if (item.Content is { } content) { ContentLists.Rename(content, name); return content.Name; }
        return Change(item, c => c.Name = Library.FreeName(name, ContentTaken)).Name;
    }

    /// <summary>The names of the items that are content. The store knows only those of the files.</summary>
    static IEnumerable<string> ContentTaken => _items.Where(i => i.Content is not null).Select(i => i.Name);

    /// <summary>Changes how an item plays: its loop, part, volume or fit.</summary>
    public static StoredCue Change(BinItem item, Action<StoredCue> change)
    {
        var cue = Store.Update(item.Id, change);
        Reload(new[] { cue });
        return cue;
    }

    /// <summary>Sets how an item comes on; null for the transition of all media.</summary>
    public static void SetTransition(BinItem item, Transition? transition)
    {
        if (item.Content is { } content) { content.Transition = transition; ContentLists.Publish(content); }
        else Change(item, c => c.Transition = transition is null ? "" : ContentJson.Write(transition));
    }

    /// <summary>Sets the filters on the picture of an item. An item that is on the screens changes at once.</summary>
    public static void SetFilters(BinItem item, IReadOnlyList<FilterUse> filters)
    {
        if (item.IsAudio || item.Filters.SequenceEqual(filters)) return;
        if (item.Content is { } content) { content.Filters = filters; ContentLists.Publish(content); }
        else { Change(item, c => c.Filters = Write(filters)); LiveState.Current.NotifyOutput(); }
    }
    public static string Write(IReadOnlyList<FilterUse> filters) => filters.Count == 0 ? "" : ContentJson.Write(filters.ToArray());

    /// <summary>Gives renamed filters their new names in the items of the bin. The items that are content follow as content does.</summary>
    internal static void FollowNames(Func<ContentKind, string, string> map)
    {
        if (!CanChange) return;
        foreach (var i in _items.Where(i => i.Content is null && i.Filters.Any(f => map(ContentKind.Shader, f.Name) != f.Name)).ToList())
        {
            i.Filters = i.Filters.Select(f => f with { Name = map(ContentKind.Shader, f.Name) }).ToArray();
            Store.Update(i.Id, c => c.Filters = Write(i.Filters));
        }
    }

    public static void Move(IReadOnlyCollection<BinItem> items, Guid? folder)
    {
        if (items.Count == 0 || !CanChange) return;
        AppLibrary.SaveNow(); // A new folder must have its row before an item can be in it.
        foreach (var i in items) if (i.Content is { } c) c.FolderId = folder;
        var files = items.Where(i => i.Content is null).Select(i => i.Id).ToList();
        if (files.Count > 0) Reload(Store.Update(files, x => x.FolderId = folder));
        if (files.Count < items.Count) ShowContent();
    }

    public static BinItem Duplicate(BinItem item)
    {
        if (item.Content is { } content) { var twin = ContentLists.Duplicate(content); return _items.First(i => i.Content == twin); }
        var copy = Store.Duplicate(item.Id);
        Reload();
        return _items.First(i => i.Id == copy.Id);
    }

    /// <summary>Deletes items. Their files go to the library's Trash folder, and Ctrl+Z or Recently deleted brings them back.</summary>
    public static void Delete(IReadOnlyCollection<BinItem> items)
    {
        foreach (var i in items.Where(i => i.Content is not null)) ContentLists.Delete(i.Content!);
        items = items.Where(i => i.Content is null).ToList();
        if (items.Count == 0) return;
        var ids = items.Select(i => i.Id).ToList();
        AppLibrary.SaveNow(); // What uses the item is linked to its id before the item goes.
        Store.Delete(ids);
        Reload();
        Trash.Push("media", items.Count == 1 ? items.First().Name : $"{items.Count} media items", () => { if (CanChange) { Store.Restore(ids); Reload(); } }, ids.Count == 1 ? ids[0] : default);
    }

    /// <summary>Shows cues of a package, which the import put in the store as deleted ones. The new folders that they are in get their rows first.</summary>
    internal static void Arrive(IReadOnlyList<(Guid Id, Action<StoredCue> SetUp)> cues)
    {
        if (!AppLibrary.SaveNow()) throw new IOException(AppLibrary.SaveError);
        Store.Arrive(cues);
        Reload();
    }

    internal static void Leave(IReadOnlyCollection<Guid> ids)
    {
        AppLibrary.SaveNow();
        Store.Delete(ids);
        Reload();
    }

    /// <summary>Gives an item with a missing file a new one.</summary>
    public static async Task RelinkAsync(BinItem item, string file)
    {
        var store = Store;
        var paths = AppLibrary.Store!.Paths;
        await Task.Run(() => store.Relink(item.Id, file, f => MediaProbe.Read(f, paths, out _)));
        if (!IsShown(store)) return;
        Reload();
        AppLibrary.RefreshStillsAsync().Watch();
    }

    /// <summary>Looks for the missing files in a folder outside the library, and copies them in. Returns how many it found.</summary>
    /// <param name="others">Gets the files that have only the name of a missing one.</param>
    public static async Task<int> FindInAsync(string folder, List<NameMatch>? others = null)
    {
        var store = Store;
        var paths = AppLibrary.Store!.Paths;
        int found = await Task.Run(() => store.FindIn(folder, f => MediaProbe.Read(f, paths, out _), others: others));
        if (!IsShown(store) || found == 0) return found;
        Reload();
        AppLibrary.RefreshStillsAsync().Watch();
        return found;
    }

    /// <summary>Gives missing items the files that have their names. Returns a line for each that failed.</summary>
    public static async Task<List<string>> UseAsync(IReadOnlyList<NameMatch> files)
    {
        var store = Store;
        var paths = AppLibrary.Store!.Paths;
        var failed = new List<string>();
        foreach (var f in files)
        {
            try { await Task.Run(() => store.Relink(f.Cue, f.File, x => MediaProbe.Read(x, paths, out _))); }
            catch (Exception e) when (AppLibrary.IsDiskError(e)) { failed.Add($"{f.Name}: {(e.InnerException ?? e).Message}"); }
        }
        if (!IsShown(store)) return failed;
        Reload();
        AppLibrary.RefreshStillsAsync().Watch();
        return failed;
    }

    /// <summary>
    /// Adds files that someone put in the library folder by hand, and removes the ones left over, which are then stored
    /// twice. A file in a folder with the name of a bin folder goes to that bin folder. Returns a line for each that failed.
    /// </summary>
    public static async Task<List<string>> AdoptAsync(IReadOnlyList<string> unknown)
    {
        var store = Store;
        var paths = AppLibrary.Store!.Paths;
        var folders = Library.Folders.ToList();
        var failed = new List<string>();
        foreach (var file in unknown)
        {
            var parent = Path.GetFileName(Path.GetDirectoryName(file));
            bool audio = MediaStore.Types.GetValueOrDefault(Path.GetExtension(file)) == MediaType.Audio;
            var folder = folders.FirstOrDefault(f => f.Kind == (audio ? FolderKind.Audio : FolderKind.Media) && LibraryPaths.FileName(f.Name) == parent);
            try { await Task.Run(() => store.Adopt(file, folder?.Id, f => MediaProbe.Read(f, paths, out _))); }
            catch (Exception e) when (AppLibrary.IsDiskError(e)) { failed.Add($"{Path.GetFileName(file)}: {(e.InnerException ?? e).Message}"); }
        }
        if (IsShown(store)) Reload();
        return failed;
    }

    /// <summary>False when the library closed, or a design scenario covers it, while a file was being copied.</summary>
    static bool IsShown(MediaStore store) => AppLibrary.Media == store && AppLibrary.IsOpen;

    internal static void FoldersChanged()
    {
        if (!CanChange) { Publish(); return; }
        AppLibrary.SaveNow();
        Store.Organize();
        Reload();
    }

    /// <summary>What uses an item: each presentation, theme, playlist and macro, by name.</summary>
    public static IReadOnlyList<string> UsedBy(BinItem item) => AppLibrary.UsedBy(item.Id);
}
