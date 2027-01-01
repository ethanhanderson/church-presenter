using System.Buffers.Binary;
using System.Text;

namespace ChurchPresenter.Storage;

/// <summary>
/// What a font file says about itself. The app reads this with its own code before Windows opens the file, because a file can come from outside.
/// </summary>
/// <param name="Extension">By the content, and not by the name of the file.</param>
/// <param name="Name">The full name with its weight, such as "Fraunces Bold". A collection has the names of all its fonts.</param>
/// <param name="Revision">The newer of two files with one name has the higher number.</param>
/// <param name="MayCopy">The mark of the maker allows a copy for another PC. It is a mark for programs, and not the whole licence.</param>
public sealed record FontFile(string Extension, string Name, double Revision, bool MayCopy)
{
    /// <summary>More than any font has. The largest ones, with all Chinese characters, have about 130 MB.</summary>
    public const long MostBytes = 256L << 20;
    public static readonly string[] Extensions = [".ttf", ".otf", ".ttc"];
    const int MostFaces = 128, MostTables = 256, MostNames = 4 << 20;

    /// <summary>Reads a file. Null when it is not a whole font. Throws only what a disk throws.</summary>
    public static FontFile? Read(string file)
    {
        using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try { return from.Length > MostBytes ? null : Read(from); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { return null; }
    }

    static FontFile Read(Stream from)
    {
        var head = At(from, 0, 12);
        if (Tag(head) != "ttcf")
        {
            var one = Face(from, 0);
            return new(one.IsPostScript ? ".otf" : ".ttf", one.Name, one.Revision, one.MayCopy);
        }
        int count = (int)Math.Min(U32(head, 8), int.MaxValue);
        if (count is 0 or > MostFaces) throw new InvalidDataException();
        var places = At(from, 12, count * 4);
        var faces = Enumerable.Range(0, count).Select(i => Face(from, U32(places, i * 4))).ToList();
        return new(".ttc", string.Join(" & ", faces.Select(f => f.Name).Distinct()), faces.Max(f => f.Revision), faces.TrueForAll(f => f.MayCopy));
    }

    static (string Name, double Revision, bool MayCopy, bool IsPostScript) Face(Stream from, long at)
    {
        var start = At(from, at, 12);
        var kind = Tag(start);
        if (kind is not ("\0\u0001\0\0" or "true" or "OTTO")) throw new InvalidDataException();
        int count = U16(start, 4);
        if (count is 0 or > MostTables) throw new InvalidDataException();
        var list = At(from, at + 12, count * 16);
        var tables = new Dictionary<string, (long At, long Length)>();
        for (int i = 0; i < count; i++)
        {
            var (place, length) = ((long)U32(list, i * 16 + 8), (long)U32(list, i * 16 + 12));
            if (place + length > from.Length || !tables.TryAdd(Tag(list.AsSpan(i * 16)), (place, length))) throw new InvalidDataException();
        }
        // Without these Windows draws nothing. The last three are the forms that outlines can have.
        if (!new[] { "head", "name", "cmap", "maxp", "hhea", "hmtx" }.All(tables.ContainsKey) || !new[] { "glyf", "CFF ", "CFF2" }.Any(tables.ContainsKey)) throw new InvalidDataException();
        var head = Table("head", 54);
        if (U32(head, 12) != 0x5F0F3CF5) throw new InvalidDataException();
        bool may = false;
        if (tables.TryGetValue("OS/2", out var os) && os.Length >= 10)
        {
            // The low four bits say how it may be used, and 0 is without a limit. 0x200 allows only pictures of its letters.
            may = (U16(Table("OS/2", 10), 8) & 0x020F) == 0;
        }
        return (NameIn(At(from, tables["name"].At, (int)Math.Min(tables["name"].Length, MostNames))), BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(4)) / 65536.0, may, kind == "OTTO");

        byte[] Table(string tag, int length) => tables[tag].Length < length ? throw new InvalidDataException() : At(from, tables[tag].At, length);
    }

    /// <summary>The full name, in English when there is one.</summary>
    static string NameIn(byte[] table)
    {
        int count = U16(table, 2), words = U16(table, 4);
        string? best = null;
        int rank = 0;
        for (int i = 0; i < count; i++)
        {
            int at = 6 + i * 12;
            var (platform, encoding, language, id, length, place) = (U16(table, at), U16(table, at + 2), U16(table, at + 4), U16(table, at + 6), U16(table, at + 8), U16(table, at + 10));
            if (id != 4 || words + place + length > table.Length) continue;
            int now = (platform, language) switch { (3, 0x409) => 4, (3, _) => 3, (0, _) => 2, (1, _) when encoding == 0 => 1, _ => 0 };
            if (now <= rank) continue;
            var text = (platform == 1 ? Encoding.Latin1 : Encoding.BigEndianUnicode).GetString(table, words + place, length);
            text = string.Concat(text.Where(c => !char.IsControl(c))).Trim();
            if (text.Length is > 0 and <= 200) (best, rank) = (text, now);
        }
        return best ?? throw new InvalidDataException();
    }

    static byte[] At(Stream from, long at, int length)
    {
        if (at < 0 || at + length > from.Length) throw new EndOfStreamException();
        var bytes = new byte[length];
        from.Position = at;
        from.ReadExactly(bytes);
        return bytes;
    }

    static string Tag(ReadOnlySpan<byte> at) => Encoding.Latin1.GetString(at[..4]);
    static int U16(byte[] from, int at) => BinaryPrimitives.ReadUInt16BigEndian(from.AsSpan(at));
    static uint U32(byte[] from, int at) => BinaryPrimitives.ReadUInt32BigEndian(from.AsSpan(at));
}
