using System.Buffers.Binary;
using System.Text;

namespace ChurchPresenter.Tests;

/// <summary>Makes small fonts that Windows opens, with a name that no real font has. Every letter is a box.</summary>
static class FontMaker
{
    /// <param name="mark">The fsType value: what the maker allows. Null for a font that does not say it.</param>
    public static byte[] Make(string family, string style = "Regular", int? mark = 0, double revision = 1, int weight = 400)
    {
        bool usual = style is "Regular" or "Bold" or "Italic" or "Bold Italic";
        var full = $"{family} {style}";
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["cmap"] = Words(0, 1, 3, 1, 0, 12, /* format 4 */ 4, 32, 0, 4, 4, 1, 0, 126, 0xFFFF, 0, 32, 0xFFFF, 0, 1, 0, 0),
            ["glyf"] = Words(1, 50, 0, 550, 700, 3, 0, 0x0101, 0x0101, 50, 500, 0, unchecked((ushort)-500), 0, 0, 700, 0, 0),
            ["head"] = [.. Words(1, 0), .. Long((uint)(int)(revision * 65536)), .. Long(0), .. Long(0x5F0F3CF5), .. Words(0, 1000), .. new byte[16], .. Words(50, 0, 550, 700, weight >= 600 ? 1 : 0, 8, 2, 0, 0)],
            ["hhea"] = Words(1, 0, 800, unchecked((ushort)-200), 0, 600, 50, 50, 550, 1, 0, 0, 0, 0, 0, 0, 0, 1),
            ["hmtx"] = Words(600, 50, 50),
            ["loca"] = Words(0, 18, 18),
            ["maxp"] = Words(1, 0, 2, 4, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0),
            ["name"] = Names(usual ? [(1, family), (2, style), (3, full), (4, full), (6, full.Replace(" ", ""))] : [(1, full), (2, "Regular"), (3, full), (4, full), (6, full.Replace(" ", "")), (16, family), (17, style)]),
            ["post"] = [.. Words(3, 0), .. new byte[28]],
        };
        if (mark is { } m)
            tables["OS/2"] = [.. Words(4, 600, weight, 5, m), .. new byte[22], .. new byte[10], .. new byte[16], .. "test"u8, .. Words(weight >= 600 ? 0x20 : 0x40, 32, 126, 800, unchecked((ushort)-200), 0, 900, 200), .. new byte[8], .. Words(500, 700, 0, 32, 1)];
        int at = 12 + tables.Count * 16;
        var (list, body) = (new List<byte>([.. Words(1, 0, tables.Count, 128, 3, tables.Count * 16 - 128)]), new List<byte>());
        foreach (var (tag, data) in tables)
        {
            list.AddRange([.. Encoding.ASCII.GetBytes(tag), .. Long(Sum(data)), .. Long((uint)(at + body.Count)), .. Long((uint)data.Length)]);
            body.AddRange(data);
            while (body.Count % 4 != 0) body.Add(0);
        }
        return [.. list, .. body];
    }

    /// <summary>A collection with these fonts. Each place in a font counts from the start of the whole file.</summary>
    public static byte[] Collect(params byte[][] fonts)
    {
        var (head, body) = (new List<byte>([.. "ttcf"u8, .. Words(1, 0), .. Long((uint)fonts.Length)]), new List<byte>());
        int start = 12 + fonts.Length * 4;
        foreach (var font in fonts)
        {
            var copy = font.ToArray();
            int at = start + body.Count;
            head.AddRange(Long((uint)at));
            for (int i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(4)); i++)
            {
                var place = copy.AsSpan(12 + i * 16 + 8);
                BinaryPrimitives.WriteUInt32BigEndian(place, BinaryPrimitives.ReadUInt32BigEndian(place) + (uint)at);
            }
            body.AddRange(copy);
        }
        return [.. head, .. body];
    }

    static byte[] Names((int Id, string Text)[] names)
    {
        var (list, words) = (new List<byte>(Words(0, names.Length, 6 + names.Length * 12)), new List<byte>());
        foreach (var (id, text) in names)
        {
            var bytes = Encoding.BigEndianUnicode.GetBytes(text);
            list.AddRange(Words(3, 1, 0x409, id, bytes.Length, words.Count));
            words.AddRange(bytes);
        }
        return [.. list, .. words];
    }

    static byte[] Words(params int[] values) => [.. values.SelectMany(v => new[] { (byte)(v >> 8), (byte)v })];
    static byte[] Long(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
    static uint Sum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i++) sum += (uint)data[i] << (24 - i % 4 * 8);
        return sum;
    }
}
