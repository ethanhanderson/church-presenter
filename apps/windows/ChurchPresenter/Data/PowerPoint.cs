using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace ChurchPresenter.Data;

/// <summary>Something of a PowerPoint file that is not here, or not the same here, with the numbers of the slides that have it.</summary>
public sealed record PowerPointNote(string Text, IReadOnlyList<int> Slides)
{
    internal const string LeftOut = "left out";
    /// <summary>The slides do not have it at all.</summary>
    public bool IsLost => Text.Contains(LeftOut, StringComparison.Ordinal);

    /// <summary>"Slide 4", or "Slides 2, 5, and 9".</summary>
    public string Where => Slides.Count switch
    {
        0 => "", 1 => $"Slide {Slides[0]}", 2 => $"Slides {Slides[0]} and {Slides[1]}",
        <= 8 => $"Slides {string.Join(", ", Slides.Take(Slides.Count - 1))}, and {Slides[^1]}",
        _ => $"Slides {string.Join(", ", Slides.Take(7))}, and {Slides.Count - 7} more",
    };
}

/// <summary>A picture, a video or a sound of the file, copied to a folder for a while. The slides use Key as its name until it is in the library.</summary>
public sealed record PowerPointMedia(string Key, string Path, MediaKind Kind, string Still)
{
    /// <summary>For a preview, before the file is in the library.</summary>
    internal SourceCatalog.Entry ToEntry() => new(Key, Kind == MediaKind.Audio ? "audio" : "media", new(Key, Kind, Picture: Still) { Source = Key }, false);
}

/// <summary>
/// The slides of a PowerPoint file as a presentation that is in no list yet: words, shapes, pictures, videos, groups, tables, notes and builds. The
/// file is not trusted: it can only give content, sizes have limits, and nothing outside of the file is read. It needs no PowerPoint.
/// </summary>
/// <param name="Item">The presentation. Its media have the names in Media.</param>
/// <param name="Notes">What the user should know, the most important first.</param>
/// <param name="Fonts">The fonts that the slides name.</param>
public sealed record PowerPointFile(ServiceItem Item, IReadOnlyList<PowerPointMedia> Media, IReadOnlyList<PowerPointNote> Notes, IReadOnlyList<string> Fonts)
{
    public static readonly string[] Extensions = [".pptx", ".ppsx", ".potx", ".pptm", ".ppsm", ".potm"];
    static readonly string[] Old = [".ppt", ".pps", ".pot"];

    /// <summary>The words of the slides in the text form of the words editor: [Welcome] starts a group, an empty line starts a slide.</summary>
    public string Words
    {
        get
        {
            var text = new System.Text.StringBuilder();
            string group = "Slide";
            foreach (var slide in Item.Slides)
            {
                var lines = slide.Objects.Where(o => o.Kind == CanvasKind.Text && !o.IsLocked && o.Text.Length > 0).OrderByDescending(o => o.Text.StartsWith(slide.SlideLabel.TrimEnd('…'), StringComparison.Ordinal) && slide.SlideLabel.Length > 0)
                    .SelectMany(o => o.Text.ReplaceLineEndings("\n").Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                if (lines.Count == 0) continue;
                if (text.Length > 0) text.Append("\n");
                if (slide.Group != group) text.Append($"[{group = slide.Group}]\n");
                // A list with levels has its signs in the text, and an en space after each one.
                foreach (var line in lines) text.Append(line[(line.IndexOf('\u2002', 0, Math.Min(line.Length, 9)) + 1)..]).Append('\n');
            }
            return text.ToString();
        }
    }

    /// <summary>Also true for the old format, so that <see cref="Read"/> can say why it does not work.</summary>
    public static bool IsOne(string path) => Extensions.Concat(Old).Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads a file. It can take some seconds, so call it on another thread. A file that is no good gives an IOException with a message for the user.</summary>
    /// <param name="folder">An empty folder for the media. The caller deletes it.</param>
    public static PowerPointFile Read(string path, string folder, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        if (Old.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) throw new PowerPointError("This is the old PowerPoint format. Open it in PowerPoint, and save it as a .pptx file.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Span<byte> head = stackalloc byte[8];
        int count = stream.ReadAtLeast(head, 8, throwOnEndOfStream: false);
        if (count == 8 && head.SequenceEqual((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])) throw new PowerPointError("This file has a password, or it is in the old PowerPoint format. Open it in PowerPoint, and save a copy without a password as a .pptx file.");
        stream.Position = 0;
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            return new PowerPointReader(new(zip), folder, Path.GetFileNameWithoutExtension(path).Trim(), progress, cancel).Read();
        }
        catch (InvalidDataException) { throw new PowerPointError("This is not a PowerPoint file, or it is damaged."); }
        catch (XmlException) { throw new PowerPointError("This PowerPoint file is damaged."); }
    }
}

/// <summary>What is wrong with a file, in words for the user.</summary>
sealed class PowerPointError(string message) : IOException(message);

/// <summary>The parts in a PowerPoint file, and how they name each other.</summary>
sealed class PowerPointParts
{
    /// <summary>Far more than a file of a church has, and less than what stops the app.</summary>
    const int MostParts = 50_000;
    const long MostXml = 64L << 20, MostFile = 8L << 30, MostCopied = 16L << 30;

    internal readonly record struct Link(string Type, string Target, bool IsOutside);
    internal sealed record Part(string Name, XElement Root, IReadOnlyDictionary<string, Link> Links)
    {
        /// <summary>The name of the first part of this type that this one uses; empty for none.</summary>
        public string Of(string type) => Links.Values.FirstOrDefault(l => !l.IsOutside && l.Type.EndsWith('/' + type, StringComparison.OrdinalIgnoreCase)).Target ?? "";
    }

    readonly Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Part?> _read = new(StringComparer.OrdinalIgnoreCase);
    long _copied;

    public PowerPointParts(ZipArchive zip)
    {
        if (zip.Entries.Count > MostParts) throw new PowerPointError("This file has too many parts.");
        foreach (var e in zip.Entries) _entries.TryAdd(e.FullName.Replace('\\', '/').TrimStart('/'), e);
    }

    public bool Has(string name) => _entries.ContainsKey(name);

    /// <summary>A part that is XML, or null when the file does not have it, or it is damaged. It is read once.</summary>
    public Part? Find(string name, bool keep = true)
    {
        if (name.Length == 0) return null;
        if (_read.TryGetValue(name, out var known)) return known;
        Part? part;
        try { part = Xml(name) is { } root ? new(name, root, LinksOf(name)) : null; }
        catch (Exception e) when (e is XmlException or InvalidDataException) { part = null; }
        if (keep) _read[name] = part;
        return part;
    }

    XElement? Xml(string name)
    {
        if (!_entries.TryGetValue(name, out var entry)) return null;
        if (entry.Length > MostXml) throw new PowerPointError("A part of this file is too large.");
        using var from = entry.Open();
        using var reader = XmlReader.Create(from, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MostXml, IgnoreComments = true, IgnoreProcessingInstructions = true });
        return XElement.Load(reader, LoadOptions.PreserveWhitespace);
    }

    Dictionary<string, Link> LinksOf(string name)
    {
        int cut = name.LastIndexOf('/');
        var (folder, file) = (name[..(cut + 1)], name[(cut + 1)..]);
        var links = new Dictionary<string, Link>();
        foreach (var r in Xml($"{folder}_rels/{file}.rels")?.All("Relationship") ?? [])
            if (r.A("Id") is { } id && r.A("Target") is { } target)
                links.TryAdd(id, new(r.A("Type") ?? "", r.A("TargetMode") == "External" ? target : Resolve(folder, target), r.A("TargetMode") == "External"));
        return links;
    }

    /// <summary>A name in the file, from the folder of the part that uses it.</summary>
    static string Resolve(string folder, string target)
    {
        target = Uri.UnescapeDataString(target.Replace('\\', '/'));
        var steps = new List<string>(target.StartsWith('/') ? [] : folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var step in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
            if (step == "..") { if (steps.Count > 0) steps.RemoveAt(steps.Count - 1); }
            else if (step != ".") steps.Add(step);
        return string.Join('/', steps);
    }

    /// <summary>Copies a part to a file. The size that the file says can be wrong, so the copy counts too.</summary>
    /// <returns>The first bytes; null when the part is not there or is too large.</returns>
    public byte[]? Copy(string name, string to, CancellationToken cancel)
    {
        if (!_entries.TryGetValue(name, out var entry) || entry.Length == 0) return null;
        if (entry.Length > MostFile) return null;
        var buffer = new byte[1 << 17];
        byte[]? head = null;
        long size = 0;
        using (var from = entry.Open())
        using (var into = File.Create(to))
            for (int n; (n = from.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) > 0;)
            {
                cancel.ThrowIfCancellationRequested();
                if ((size += n) > MostFile || (_copied += n) > MostCopied) throw new PowerPointError("The pictures and videos in this file are too large.");
                head ??= buffer[..Math.Min(n, 32)];
                into.Write(buffer, 0, n);
            }
        return head;
    }
}

/// <summary>Reads the XML of Office by the local names, because a strict file has other namespaces than a usual one.</summary>
static class OfficeXml
{
    /// <summary>The children with this name. What a newer Office says in two ways gives the way that every version knows.</summary>
    public static IEnumerable<XElement> All(this XElement? e, string name) => e.Kids().Where(c => c.Name.LocalName == name);

    public static IEnumerable<XElement> Kids(this XElement? e)
    {
        foreach (var c in e?.Elements() ?? [])
            if (c.Name.LocalName != "AlternateContent") yield return c;
            else foreach (var inner in (c.Elements().LastOrDefault(x => x.Name.LocalName == "Fallback" && x.HasElements) ?? c.Elements().FirstOrDefault(x => x.Name.LocalName == "Choice")).Kids()) yield return inner;
    }

    public static XElement? E(this XElement? e, string name) => e.All(name).FirstOrDefault();
    public static XElement? E(this XElement? e, string name, string then) => e.E(name).E(then);
    public static XElement? E(this XElement? e, string name, string then, string last) => e.E(name).E(then).E(last);

    /// <summary>An attribute without a namespace.</summary>
    public static string? A(this XElement? e, string name) => e?.Attribute(name)?.Value;
    /// <summary>The name of another part: r:id, r:embed or r:link.</summary>
    public static string? Link(this XElement? e, string name) => e?.Attributes().FirstOrDefault(a => a.Name.LocalName == name && a.Name.NamespaceName.Length > 0)?.Value;

    public static double N(this XElement? e, string name, double usual = 0) => Number(e.A(name), usual);
    public static double Number(string? s, double usual) => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? Math.Clamp(v, -1e12, 1e12) : usual;
    public static bool? Yes(this XElement? e, string name) => e.A(name) switch { null => null, "1" or "true" or "on" => true, _ => false };
    /// <summary>A part of a whole: 100000 and 100% are 1.</summary>
    public static double Part(this XElement? e, string name, double usual = 0) => e.A(name) is not { } s ? usual : s.EndsWith('%') ? Number(s[..^1], usual * 100) / 100 : Number(s, usual * 100_000) / 100_000;
}
