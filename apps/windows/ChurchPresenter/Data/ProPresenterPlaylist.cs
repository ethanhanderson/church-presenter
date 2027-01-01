using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>What a line of a playlist is. Other is a kind that the app does not know, such as a place that waits for a presentation.</summary>
public enum PlaylistItemKind { Header, Cue, Presentation, Other }

/// <summary>A playlist of ProPresenter: a service with its headers.</summary>
public sealed record ProPresenterPlaylist(string Name, IReadOnlyList<ProPresenterPlaylist.Item> Items)
{
    /// <param name="Cue">For a cue: the item that does the same. Its media go by their keys.</param>
    /// <param name="Path">For a presentation: the path of its file as ProPresenter wrote it.</param>
    /// <param name="Arrangement">The name of the arrangement that this service plays; empty for the one of the song.</param>
    /// <param name="ArrangementId">Its id in the file of the presentation. Newer files have only that.</param>
    public sealed record Item(PlaylistItemKind Kind, string Name, Color? Color, ServiceItem? Cue, string Path, string Arrangement, string ArrangementId, IReadOnlyList<ImportNote> Notes)
    {
        /// <summary>The name of the presentation: the one of its file.</summary>
        public string Title => System.IO.Path.GetFileNameWithoutExtension(Path[(Path.LastIndexOf('/') + 1)..]).Trim();
        /// <summary>The library of ProPresenter that it is in, which is the folder of its file; empty when the path has none.</summary>
        public string Folder => Path.Split('/') is { Length: > 1 } parts && !parts[^2].Equals("Libraries", StringComparison.OrdinalIgnoreCase) ? parts[^2].Trim() : "";
    }
}

/// <summary>
/// A playlist file of ProPresenter 7 or later: a zip file with the playlists, their presentations and the media. It is not trusted: nothing outside of it is
/// read, and nothing of it is written here. Requires: one thread at a time.
/// </summary>
public sealed partial class ProPresenterPlaylistFile : IDisposable
{
    public const string Extension = ".proplaylist";
    const long LargestText = 64L << 20;
    const int MostEntries = 20_000, MostItems = 5_000, Deepest = 8;

    readonly ZipArchive _zip;
    /// <summary>The files by their name without a folder.</summary>
    readonly ILookup<string, (string Path, ZipArchiveEntry Entry)> _files;
    readonly List<ProPresenterMedia> _media = [];
    readonly Dictionary<string, ProtoMessage?> _presentations = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsOne(string path) => Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<ProPresenterPlaylist> Playlists { get; }
    /// <summary>What the cues use, and the presentations that were read.</summary>
    public IReadOnlyList<ProPresenterMedia> Media => _media;

    ProPresenterPlaylistFile(ZipArchive zip)
    {
        _zip = zip;
        if (zip.Entries.Count > MostEntries) throw new InvalidDataException();
        _files = zip.Entries.Where(e => e.Name.Length > 0).Select(e => (Path: Plain(e.FullName), Entry: e)).ToLookup(e => NameOf(e.Path), StringComparer.OrdinalIgnoreCase);
        var data = zip.Entries.FirstOrDefault(e => e.FullName is "data" or "./data") ?? throw new ProPresenterError("There is no playlist in this file.");
        var found = new List<ProPresenterPlaylist>();
        int items = 0;
        void Look(ProtoMessage playlist, int depth)
        {
            if (depth > Deepest) return;
            foreach (var inner in playlist.Message(12).All(1)) Look(inner, depth + 1);
            var lines = playlist.Message(13).All(1).ToList();
            if (lines.Count == 0) return;
            if ((items += lines.Count) > MostItems) throw new ProPresenterError("This file has too many items.");
            found.Add(new(playlist.Text(2).Trim() is { Length: > 0 } name ? name : "Playlist", lines.Select(Read).ToList()));
        }
        var document = new ProtoMessage(Bytes(data));
        Look(document.Message(3), 0);
        if (found.Count == 0) throw new ProPresenterError("The playlist in this file is empty.");
        Playlists = found;
    }

    /// <summary>Opens a file. One that is no good gives an IOException with a message for the user.</summary>
    public static ProPresenterPlaylistFile Open(string path)
    {
        ZipArchive? zip = null;
        try { return new(zip = new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))); }
        catch (Exception e)
        {
            zip?.Dispose();
            if (e is InvalidDataException) throw new ProPresenterError("This is not a playlist of ProPresenter 7 or later, or it is damaged.");
            throw;
        }
    }

    public void Dispose() => _zip.Dispose();

    ProPresenterPlaylist.Item Read(ProtoMessage item)
    {
        var (name, path, arrangement, id) = (item.Text(2).Trim(), "", "", "");
        var (kind, notes) = (PlaylistItemKind.Other, (IReadOnlyList<ImportNote>)[]);
        ServiceItem? cue = null;
        Color? color = null;
        if (item.Has(3))
        {
            kind = PlaylistItemKind.Header;
            color = ProPresenterReader.ColorOf(item.Message(3).Message(1));
            if (item.Message(3).Has(2)) notes = new[] { new ImportNote($"The actions of the header are {ImportNote.LeftOut}.", []) };
        }
        else if (item.Has(5))
        {
            kind = PlaylistItemKind.Cue;
            if (name.Length == 0) name = item.Message(5).Text(2).Trim() is { Length: > 0 } own ? own : "Cue";
            (cue, notes) = new ProPresenterReader(_media).Cue(item.Message(5), name);
        }
        else if (item.Has(4) && ProPresenterReader.PathOfUrl(item.Message(4).Message(1)) is { Length: > 0 } file)
        {
            (kind, path, arrangement, id) = (PlaylistItemKind.Presentation, file, item.Message(4).Text(5).Trim(), ProPresenterReader.IdOf(item.Message(4).Message(2)));
            if (item.Message(4).Int(3) == 1) notes = new[] { new ImportNote("It shows as an announcement there. Here it shows as the other items do.", []) };
        }
        return new(kind, name, color, cue, path, arrangement, id, notes);
    }

    /// <summary>The presentation of an item, or null when the file does not have it. One that cannot be read gives an IOException.</summary>
    public ProPresenterFile? Presentation(ProPresenterPlaylist.Item item)
    {
        try { return DataOf(item) is { } data ? new ProPresenterReader(_media).Song(data, item.Title, IsSong(data) ? ItemKind.Song : ItemKind.Presentation) : null; }
        catch (InvalidDataException) { throw new ProPresenterError("This is not a file of ProPresenter 7 or later, or it is damaged."); }
    }

    ProtoMessage? DataOf(ProPresenterPlaylist.Item item)
    {
        if (_presentations.TryGetValue(item.Path, out var known)) return known;
        _presentations[item.Path] = null;
        return _presentations[item.Path] = Find(item.Path) is { } entry ? new(Bytes(entry)) : null;
    }

    /// <summary>The name of the arrangement that the item plays; empty for the one of the song.</summary>
    public string ArrangementOf(ProPresenterPlaylist.Item item)
    {
        if (item.Arrangement.Length > 0 || item.ArrangementId.Length == 0) return item.Arrangement;
        try { return DataOf(item)?.All(11).FirstOrDefault(a => ProPresenterReader.IdOf(a.Message(1)) == item.ArrangementId)?.Text(2).Trim() ?? ""; }
        catch (InvalidDataException) { return ""; }
    }

    /// <summary>ProPresenter has one kind of presentation. A song has details of CCLI, an arrangement, or a group with the name of a part of a song.</summary>
    static bool IsSong(ProtoMessage file) => file.Has(11) || ProPresenterReader.InfoOf(file.Message(14)) is not null
        || file.All(12).Select(g => g.Message(1).Text(2)).Concat(file.All(24).Select(n => n.Message(2).Text(1))).Any(name => SongPart().IsMatch(name.Trim()));

    [GeneratedRegex(@"^(verse|chorus|pre-?chorus|bridge|refrain|tag|vamp)\b", RegexOptions.IgnoreCase)] private static partial Regex SongPart();

    /// <summary>The size of a media file and a way to open it, or null when the file does not have it.</summary>
    /// <remarks>Requires: a thread that is not the one of the window.</remarks>
    public (long Bytes, Func<Stream> Open)? FileOf(ProPresenterMedia media)
    {
        if (Find(media.Path) is not { } entry) return null;
        if (media.Crop == default) return (entry.Length, entry.Open);
        try
        {
            var cut = Cut(Bytes(entry), media.Crop);
            return (cut.Length, () => new MemoryStream(cut));
        }
        // It is no picture that Windows can read, so it comes as it is.
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException) { return (entry.Length, entry.Open); }
    }

    static byte[] Cut(byte[] file, (double Left, double Top, double Right, double Bottom) crop)
    {
        using var whole = CanvasBitmap.LoadAsync(CanvasDevice.GetSharedDevice(), new MemoryStream(file).AsRandomAccessStream(), 96).AsTask().GetAwaiter().GetResult();
        var (w, h) = (Math.Max(1, Math.Round(whole.Size.Width - crop.Left - crop.Right)), Math.Max(1, Math.Round(whole.Size.Height - crop.Top - crop.Bottom)));
        using var target = new CanvasRenderTarget(whole.Device, (float)w, (float)h, 96);
        using (var ds = target.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(0, 0, 0, 0));
            ds.DrawImage(whole, (float)-Math.Round(crop.Left), (float)-Math.Round(crop.Top));
        }
        using var to = new MemoryStream();
        target.SaveAsync(to.AsRandomAccessStream(), CanvasBitmapFileFormat.Png).AsTask().GetAwaiter().GetResult();
        return to.ToArray();
    }

    static string Plain(string path) => path.Replace('\\', '/').TrimStart('/');
    static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The file with this path. An export can leave out the start of a path, so the one that has the most of its end counts.</summary>
    ZipArchiveEntry? Find(string path)
    {
        var parts = path.Split('/');
        int Same(string other) => parts.Reverse().Zip(other.Split('/').Reverse()).TakeWhile(p => p.First.Equals(p.Second, StringComparison.OrdinalIgnoreCase)).Count();
        return _files[NameOf(path)].OrderByDescending(f => Same(f.Path)).FirstOrDefault().Entry;
    }

    static byte[] Bytes(ZipArchiveEntry entry)
    {
        if (entry.Length > LargestText) throw new InvalidDataException();
        using var from = entry.Open();
        using var to = new MemoryStream();
        var part = new byte[81920];
        for (int n; (n = from.Read(part)) > 0; to.Write(part, 0, n)) if (to.Length > LargestText) throw new InvalidDataException(); // The size in the file can be wrong.
        return to.ToArray();
    }
}
