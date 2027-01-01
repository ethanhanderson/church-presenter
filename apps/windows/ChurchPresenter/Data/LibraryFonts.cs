using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>Where a font is that content uses. Waits: it is in Windows, and the app uses it after the next start. Stored: only the library has it.</summary>
public enum FontPlace { Here, Waits, Stored, Missing }

/// <summary>Why the library has no copy of a font that is on this PC.</summary>
public enum FontLimit { None, OfWindows, NoCopies, OtherProgram }

/// <summary>A font that the content of the library names.</summary>
/// <param name="Files">The copies in the library: one file for each weight and style, or one for all of them.</param>
/// <param name="IsShown">An item uses it that is not deleted.</param>
public sealed record LibraryFont(string Family, FontPlace Place, FontLimit Limit, IReadOnlyList<StoredFont> Files, bool IsShown)
{
    public long Bytes => Files.Sum(f => f.Bytes);
}

/// <summary>
/// The fonts of the open library. The library keeps a copy of each font that its content uses, when the maker of the font allows it. So a copy of the
/// library, or a package, can bring the fonts to a PC that does not have them. Content names a font by its family, as before.
///
/// It looks after the library opened, and some time after a save that names other fonts. Ensures: it installs nothing by itself; a font that Windows
/// brings is never copied. The work runs on another thread, and <see cref="Changed"/> comes on the UI thread.
/// </summary>
public static partial class LibraryFonts
{
    /// <summary>All the fonts that content names, but for those of the Windows interface, which each PC has.</summary>
    public static IReadOnlyList<LibraryFont> All { get; private set; } = [];
    public static event Action? Changed;
    public static LibraryFont? Find(string family) => All.FirstOrDefault(f => f.Family.Equals(family, StringComparison.OrdinalIgnoreCase));

    /// <summary>Fonts that the user does not want in a package. The library keeps the list, so that a font that costs money does not go along the next time.</summary>
    public static HashSet<string> LeftOut { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Why the library has no copy of a font, as the end of a line.</summary>
    public static string WhyNoCopy(LibraryFont f) => f.Limit switch
    {
        FontLimit.OfWindows => "it comes with Windows",
        FontLimit.NoCopies => "its maker does not allow copies",
        FontLimit.OtherProgram => "another program brings it",
        _ => "it is not on this PC",
    };

    /// <summary>A font of the Windows interface. Each PC has it, or nobody can install it.</summary>
    public static bool IsOfInterface(string family) => family.StartsWith("Segoe UI", StringComparison.OrdinalIgnoreCase);

    /// <summary>The fonts that the words need and that this PC does not have.</summary>
    public static IReadOnlyList<LibraryFont> Gone => All.Where(f => f.IsShown && f.Place is (FontPlace.Stored or FontPlace.Missing)).ToList();
    public static IReadOnlyList<LibraryFont> Waiting => All.Where(f => f.Place == FontPlace.Waits).ToList();

    // ---- Follow the library ----

    sealed record Uses(bool IsDeleted, string[] Fonts);

    static LibraryStore? _store;
    static FontStore? _fonts;
    static CancellationTokenSource _stop = new();
    static ConcurrentDictionary<Guid, Uses> _uses = [];
    static bool _read;
    static readonly SemaphoreSlim One = new(1);
    static Timer? _later;

    internal static FontStore? Store => _fonts;

    /// <summary>A library opened. The start of the app has enough to do, so the first look comes a little later.</summary>
    internal static void Open(LibraryStore store)
    {
        Close();
        (_store, _fonts, _stop, _uses, _read) = (store, new(store.Paths), new(), [], false);
        // A test has no UI thread. It looks when it wants to.
        if (App.Queue is not null) Later(TimeSpan.FromSeconds(3));
    }

    /// <summary>Ensures: nothing of this class works on the folder of the library any more.</summary>
    internal static void Close()
    {
        if (_store is null) return;
        _later?.Dispose();
        _stop.Cancel();
        One.Wait();
        One.Release();
        (_store, _fonts, _later, All) = (null, null, null, []);
    }

    static void Later(TimeSpan time)
    {
        _later?.Dispose();
        _later = new(_ => LookAsync().Watch(), null, time, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Content was saved. Any thread.</summary>
    /// <param name="saved">The items of the save. Json is null when only the place, the name or the delete of an item is new.</param>
    internal static void Saw(IEnumerable<(Guid Id, string? Json, bool IsDeleted)> saved)
    {
        bool other = false;
        foreach (var (id, json, gone) in saved)
        {
            var was = _uses.GetValueOrDefault(id);
            if (json is null && was is null) continue; // The first look reads it.
            var now = new Uses(gone, json is null ? was!.Fonts : NamesIn(json));
            if (was is not null && was.IsDeleted == gone && was.Fonts.SequenceEqual(now.Fonts) || was is null && now.Fonts.Length == 0) continue;
            (_uses[id], other) = (now, true);
        }
        // Someone who looks for a font tries some of them, and each try is a save.
        if (other && App.Queue is not null) Later(TimeSpan.FromSeconds(10));
    }

    [GeneratedRegex("\"FontFamily\":(\"(?:[^\"\\\\]|\\\\.)+\")")] private static partial Regex Name();

    /// <summary>The fonts that stored content names. To read each song as objects would take much longer.</summary>
    internal static string[] NamesIn(string json) => Name().Matches(json).Select(m => m.Groups[1].Value).Distinct().Select(n => JsonSerializer.Deserialize<string>(n)!)
        .Where(n => !IsOfInterface(n)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();

    // ---- Look ----

    /// <summary>
    /// Finds out where each font is, and copies those that the library does not have yet. Ensures: <see cref="All"/> is of now. Nothing happens without a library.
    /// </summary>
    public static async Task LookAsync()
    {
        if (_store is not { } store || _fonts is not { } fonts) return;
        var stop = _stop.Token;
        IReadOnlyList<LibraryFont> found;
        try
        {
            found = await Task.Run(async () =>
            {
                await One.WaitAsync(stop);
                try { return Look(store, fonts, stop); } finally { One.Release(); }
            }, stop);
        }
        catch (OperationCanceledException) { return; }
        // The library closed meanwhile, or the disk refuses. The next look tries it again, and the fonts are extra.
        catch (Exception e) when (AppLibrary.IsDiskError(e) || _store != store) { if (_store == store) App.LogCrash("Fonts", e); return; }
        if (App.Queue is not { HasThreadAccess: false } queue) { Show(); return; }
        var shown = new TaskCompletionSource();
        if (queue.Post(() => { Show(); shown.SetResult(); })) await shown.Task;

        void Show()
        {
            if (_store != store) return;
            bool same = found.Count == All.Count && found.Zip(All).All(p => (p.First.Family, p.First.Place, p.First.Limit, p.First.IsShown, p.First.Files.Count) == (p.Second.Family, p.Second.Place, p.Second.Limit, p.Second.IsShown, p.Second.Files.Count));
            All = found;
            if (!same) Changed?.Invoke();
        }
    }

    static List<LibraryFont> Look(LibraryStore store, FontStore fonts, CancellationToken stop)
    {
        bool first = !_read;
        if (first) { ReadUses(store, stop); _read = true; }
        var uses = _uses.Values.ToList();
        var shown = uses.Where(u => !u.IsDeleted).SelectMany(u => u.Fonts).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = uses.SelectMany(u => u.Fonts).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var kept = fonts.All().ToList();
        var found = new List<LibraryFont>();
        foreach (var family in all)
        {
            stop.ThrowIfCancellationRequested();
            var (isHere, files) = SystemFonts.Find(family);
            var limit = isHere ? Keep(fonts, kept, files, stop) : FontLimit.None;
            var place = isHere ? FontFacts.Has(family) ? FontPlace.Here : FontPlace.Waits : kept.Exists(f => IsOf(f, family)) ? FontPlace.Stored : FontPlace.Missing;
            found.Add(new(family, place, limit, kept.Where(f => IsOf(f, family)).ToList(), shown.Contains(family)));
        }
        if (first) fonts.Tidy(kept, f => all.Exists(a => IsOf(f, a)), AppLibrary.KeepDeleted);
        return found;
    }

    /// <summary>Reads which fonts each item names. In parts, because the window waits while the database reads.</summary>
    static void ReadUses(LibraryStore store, CancellationToken stop)
    {
        foreach (var part in store.Read(db => db.Documents.Select(d => d.Id).ToList()).Chunk(50))
        {
            stop.ThrowIfCancellationRequested();
            foreach (var d in store.Read(db => db.Documents.Where(d => part.Contains(d.Id)).Select(d => new { d.Id, d.Json, IsDeleted = d.DeletedAt != null }).ToList()))
                if (NamesIn(d.Json) is { Length: > 0 } names) _uses.TryAdd(d.Id, new(d.IsDeleted, names)); // A save meanwhile knows it better.
        }
    }

    /// <summary>The names of the family of each file that was read, by hash.</summary>
    static readonly ConcurrentDictionary<string, IReadOnlyList<string>> Families = [];
    internal static IReadOnlyList<string> FamiliesOf(StoredFont f) => Families.GetOrAdd(f.Sha256, _ => SystemFonts.FamiliesIn(f.File));
    static bool IsOf(StoredFont f, string family) => FamiliesOf(f).Contains(family, StringComparer.OrdinalIgnoreCase);

    /// <summary>The hash of each installed file that was read. The time says when it is another one.</summary>
    static readonly ConcurrentDictionary<(string File, DateTime Changed), string> Hashes = [];

    /// <summary>Copies the files of a family that are not in the library. Ensures: all of them or none, because a family without its bold is a trap.</summary>
    static FontLimit Keep(FontStore fonts, List<StoredFont> kept, IReadOnlyList<string> files, CancellationToken stop)
    {
        if (files.Any(SystemFonts.IsOfWindows)) return FontLimit.OfWindows;
        if (files.Count == 0 || !files.All(SystemFonts.IsInstalled)) return FontLimit.OtherProgram;
        try
        {
            string HashOf(string file) => Hashes.GetOrAdd((file, File.GetLastWriteTimeUtc(file)), _ => MediaFiles.Hash(file));
            var fresh = files.Where(f => !kept.Exists(k => k.Sha256 == HashOf(f))).ToList();
            if (fresh.Exists(f => FontFile.Read(f) is not { MayCopy: true })) return FontLimit.NoCopies;
            foreach (var f in fresh) if (fonts.Add(f, stop) is { } copy) kept.Add(copy);
        }
        // Somebody takes the font away just now. Without a copy it is as one that is not allowed, until the next look.
        catch (FileNotFoundException) { }
        return FontLimit.None;
    }

    // ---- Install ----

    /// <summary>
    /// Installs fonts of the library for the user of now. Ensures: the output looks as before until the next start; a family that is on this PC stays as
    /// it is. Throws what a disk throws.
    /// </summary>
    public static async Task InstallAsync(IEnumerable<LibraryFont> fonts)
    {
        var list = fonts.ToList();
        try
        {
            await Task.Run(() =>
            {
                _ = FontFacts.All; // The list must be of the time before.
                foreach (var f in list) if (!SystemFonts.Find(f.Family).IsHere) SystemFonts.Install(Newest(f.Files));
            });
        }
        catch (System.Security.SecurityException e) { throw new UnauthorizedAccessException(e.Message, e); }
        finally { await LookAsync(); }
    }

    /// <summary>Two PCs can have two versions of one font, and the library then has the files of both.</summary>
    internal static List<StoredFont> Newest(IEnumerable<StoredFont> files) =>
        files.GroupBy(f => f.Facts.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(f => f.Facts.Revision).ThenBy(f => f.Sha256, StringComparer.Ordinal).First()).ToList();

}
