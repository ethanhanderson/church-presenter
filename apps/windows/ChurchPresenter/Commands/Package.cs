using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>
/// The format of a package: a zip file that moves content to another library. package.json says what is in it, content.json has the items in
/// the form of cpres get, media\ has the files, and fonts\ has the fonts. What belongs to one PC stays there: screens, looks, layers, cameras, microphones, captures
/// and settings. A package comes from outside, so the reader trusts nothing in it: only names from package.json are opened, no name in it
/// becomes a path, and each size has a limit.
/// </summary>
static class Package
{
    public const string Extension = ".cppackage";
    /// <summary>Goes up when an older app would read a package wrong. A new property needs no new number.</summary>
    public const int Format = 1;

    const string HeadFile = "package.json", ContentFile = "content.json";
    const int MostItems = 20_000, MostFonts = 1000;
    const long MostText = 256L << 20;
    /// <summary>Of one file: more than any disk of a church has, and few enough that a sum of them is a number.</summary>
    const long MostBytes = 1L << 42;
    /// <summary>Of all fonts of a package together.</summary>
    public const long MostFontBytes = 1L << 30;

    /// <summary>The kinds that go along. The others describe the screens, the layers and the devices of one PC.</summary>
    static readonly string[] Portable = ["style", "shader", "media", "theme", "group", "label", "presentation", "prop", "mask", "stage-layout", "timer", "message", "audio-playlist", "macro", "playlist"];
    public static bool Moves(Kind kind) => Portable.Contains(kind.Key);

    /// <param name="Path">The place in the zip; null when the package does not have the file.</param>
    public sealed record MediaFile(string Name, string Sha256, long Bytes, string? Path = null);
    /// <param name="IsRoot">Somebody chose it. The others came along because a chosen item uses them.</param>
    /// <param name="OnlyInService">A presentation that is not in the list of the library, such as a passage from the search.</param>
    public sealed record Entry(string Kind, string Id, bool IsRoot, DateTime? Modified = null, bool OnlyInService = false, MediaType? Type = null, MediaFile? File = null);
    /// <param name="Fonts">Null in a package from before fonts went along. An app from that time does not see them, and reads the rest.</param>
    public sealed record Head(int Format, string App, string Title, DateTime Created, Entry[] Items, FontEntry[]? Fonts = null);
    /// <summary>A font file. Its place in the zip comes from its content, so the package cannot name another one.</summary>
    /// <param name="Families">The names that content can use for it.</param>
    /// <param name="Name">For a person who reads the package.</param>
    public sealed record FontEntry(string[] Families, string Name, string Extension, string Sha256, long Bytes)
    {
        internal string Place => $"fonts/{Sha256}{Extension}";
        /// <summary>The values can be true. The file itself is checked when it comes out.</summary>
        internal bool IsGood => Families is { Length: > 0 and <= 16 } && Families.All(f => f is { Length: > 0 and <= 200 }) && Name is { Length: > 0 and <= 400 } && FontFile.Extensions.Contains(Extension) && FontStore.IsHash(Sha256) && Bytes is > 0 and <= FontFile.MostBytes;
    }

    /// <summary>One item of a package that was read.</summary>
    public sealed record Packed(Entry Entry, Kind Kind, string Name, string Folder, JsonObject Content);

    /// <summary>Takes out what a kind keeps for one library: the folder id of a shader, and which theme new presentations get.</summary>
    public static JsonObject Strip(Kind kind, JsonObject content)
    {
        if (kind.Key == "shader") content.Remove(nameof(Shader.FolderId));
        if (kind.Key == "theme") content.Remove(nameof(Theme.ForNew));
        return content;
    }

    /// <summary>The fonts that content names.</summary>
    public static HashSet<string> FontsIn(IEnumerable<JsonNode> contents)
    {
        var fonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in contents) Look(c);
        return fonts;
        void Look(JsonNode? node)
        {
            if (node is JsonArray list) foreach (var n in list) Look(n);
            if (node is not JsonObject o) return;
            foreach (var (name, value) in o)
                if (name == nameof(CanvasObject.FontFamily) && value is JsonValue v && v.TryGetValue<string>(out var font)) { if (font.Length > 0) fonts.Add(font); }
                else Look(value);
        }
    }

    // ---- Write ----

    /// <summary>
    /// Writes a package. Ensures: the file is there only when it is whole; one that was there before stays until then. Runs on any thread.
    /// </summary>
    /// <param name="sources">The media and the fonts to put in, by hash, with their place on the disk.</param>
    public static void Write(string file, Head head, JsonArray content, IReadOnlyDictionary<string, string> sources, IProgress<double>? progress, CancellationToken cancel)
    {
        var part = file + ".part";
        try
        {
            using (var zip = new ZipArchive(new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None), ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                var files = head.Items.Select(i => i.File).OfType<MediaFile>().Where(f => f.Path is not null).Select(f => (Path: f.Path!, f.Sha256, f.Bytes, Level: CompressionLevel.NoCompression))
                    .Concat((head.Fonts ?? []).Select(f => (Path: f.Place, f.Sha256, f.Bytes, Level: CompressionLevel.Optimal))).DistinctBy(f => f.Path).ToList();
                long done = 0, all = Math.Max(1, files.Sum(f => f.Bytes));
                Text(zip, HeadFile, ContentJson.Write(head));
                Text(zip, ContentFile, content.ToJsonString(Json.Text));
                var buffer = new byte[1 << 20];
                foreach (var f in files)
                {
                    // A video does not get smaller, so do not spend the time.
                    using var to = zip.CreateEntry(f.Path, f.Level).Open();
                    using var from = new FileStream(sources[f.Sha256], FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
                    for (int n; (n = from.Read(buffer)) > 0;)
                    {
                        cancel.ThrowIfCancellationRequested();
                        to.Write(buffer, 0, n);
                        done += n;
                        progress?.Report(Math.Min(1, (double)done / all));
                    }
                }
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(part, file, true);
        }
        catch { try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw; }

        static void Text(ZipArchive zip, string name, string text)
        {
            using var to = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            to.Write(Encoding.UTF8.GetBytes(text));
        }
    }

    // ---- Read ----

    /// <summary>Reads what a package has, without the media. Throws a CommandException when it is no package or a newer one. Runs on any thread.</summary>
    public static (Head Head, List<Packed> Items) Read(string file)
    {
        try
        {
            using var zip = Open(file);
            var head = ContentJson.Read<Head>(Text(zip, HeadFile));
            if (head?.Format > Format) throw CommandException.Invalid("A newer version of ChurchPresenter made this package. Update the app on this PC first.");
            if (Json.Parse(Text(zip, ContentFile)) is not JsonArray docs || head is null || head.Items is null || head.Items.Any(i => i is null || i.Kind is null || i.Id is null) || head.Format < 1 || docs.Count != head.Items.Length) throw new JsonException("The two lists differ.");
            if (docs.Count > MostItems) throw CommandException.Invalid($"The package has {docs.Count} items. The app can read {MostItems}.");
            if (head.Fonts?.Length > MostFonts) throw CommandException.Invalid($"The package has {head.Fonts.Length} fonts. The app can read {MostFonts}.");
            var items = new List<Packed>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < docs.Count; i++)
            {
                var (e, doc) = (head.Items[i], docs[i] as JsonObject);
                string? Word(string name) => doc?[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
                if (doc is null || Word("kind") != e.Kind || Word("id") != e.Id || !Guid.TryParse(e.Id, out _) || !seen.Add(e.Id) || Word("name") is not { } name || doc["content"] is not JsonObject content)
                    throw new JsonException($"Item {i + 1} has no kind, id, name or content of its own.");
                if (Array.Find(Portable, k => k == e.Kind) is null) throw CommandException.Invalid($"The package has something of the kind \"{e.Kind}\", which does not move between PCs.");
                if (e.Kind == "media" != e.Type is not null || e.File is { } f && (e.Kind != "media" || !IsGood(f, e.Type))) throw new JsonException($"The file of \"{name}\" is not described well.");
                doc.Remove("content");
                items.Add(new(e, Kinds.Of(e.Kind), OneLine(name), OneLine(Word("folder") ?? ""), content));
            }
            return (head with { Title = OneLine(head.Title ?? "") }, items);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or NotSupportedException or InvalidOperationException or DecoderFallbackException or ArgumentException)
        {
            throw CommandException.Invalid($"{Path.GetFileName(file)} is not a package of ChurchPresenter, or it is damaged.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw CommandException.Invalid($"The app cannot read {Path.GetFileName(file)}. {e.Message}"); }

        static string OneLine(string text) => text.ReplaceLineEndings(" ").Replace('\t', ' ').Trim();
        static bool IsGood(MediaFile f, MediaType? type) => f.Name is { Length: > 0 } && f.Bytes is >= 0 and <= MostBytes && f.Sha256 is { Length: 64 } && f.Sha256.All(char.IsAsciiHexDigitLower)
            && MediaStore.Types.GetValueOrDefault(Path.GetExtension(f.Name)) == type;
    }

    public static ZipArchive Open(string file) => new(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read), ZipArchiveMode.Read, false, Encoding.UTF8);

    /// <summary>The text of an entry. The length in a zip can be a lie, so count what comes.</summary>
    static string Text(ZipArchive zip, string name)
    {
        using var from = (zip.GetEntry(name) ?? throw new InvalidDataException($"There is no {name}.")).Open();
        using var all = new MemoryStream();
        var buffer = new byte[1 << 16];
        for (int n; (n = from.Read(buffer)) > 0;)
        {
            if (all.Length + n > MostText) throw new InvalidDataException($"{name} is too long.");
            all.Write(buffer, 0, n);
        }
        return new UTF8Encoding(false, true).GetString(all.GetBuffer(), 0, (int)all.Length);
    }
}
