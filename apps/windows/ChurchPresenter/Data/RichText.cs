using System.Globalization;
using System.Text;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>Some letters of a rich text with one look. Size is in points, and a null Color is the one of the system.</summary>
public sealed record RichRun(int Start, int Length, string Font, double Size, bool Bold, bool Italic, bool Underline, bool Strike, Color? Color)
{
    internal bool LooksLike(RichRun o) => (Font, Size, Bold, Italic, Underline, Strike, Color) == (o.Font, o.Size, o.Bold, o.Italic, o.Underline, o.Strike, o.Color);
}

/// <summary>
/// The words of a text in the Rich Text Format, and the looks that its letters have. Ensures: the words are complete, letter by letter; a new paragraph
/// and a new line are both "\n", and the runs cover all letters in order. Pictures, lists and styles of the format are not read.
/// </summary>
public sealed record RichText(string Text, IReadOnlyList<RichRun> Runs)
{
    static RichText() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>A group of the file starts with the look of the one around it, and its end brings that back.</summary>
    struct Look
    {
        public int Font, Color, AfterCode;
        public double Size;
        public bool Bold, Italic, Underline, Strike;
        public Place In;
    }
    enum Place { Words, Fonts, Colors, WideColors, Nowhere }

    public static RichText Read(ReadOnlySpan<byte> file)
    {
        var words = new StringBuilder();
        var runs = new List<RichRun>();
        var fonts = new Dictionary<int, string>();
        var colors = new List<Color?>();
        var wide = new List<Color?>();
        var groups = new Stack<Look>();
        var usual = new Look { Size = 12, AfterCode = 1 };
        var look = usual;
        var page = Encoding.GetEncoding(1252);
        var bytes = new List<byte>();
        var name = new StringBuilder();
        var (red, green, blue, parts) = ((int?)null, 0, 0, new List<double>());
        int skip = 0, font = 0;
        bool optional = false;

        Color? ColorOf(int index)
        {
            if (index >= 0 && index < wide.Count && wide[index] is { } exact) return exact;
            return index >= 0 && index < colors.Count ? colors[index] : null;
        }
        void Put(string s)
        {
            if (s.Length == 0) return;
            var run = new RichRun(words.Length, s.Length, fonts.GetValueOrDefault(look.Font, ""), look.Size, look.Bold, look.Italic, look.Underline, look.Strike, ColorOf(look.Color));
            if (runs.Count > 0 && runs[^1].LooksLike(run)) runs[^1] = runs[^1] with { Length = runs[^1].Length + s.Length };
            else runs.Add(run);
            words.Append(s);
        }
        // Two bytes can be one letter, so the bytes of a code page wait until something else comes.
        void Flush() { if (bytes.Count > 0) { Put(page.GetString([.. bytes])); bytes.Clear(); } }
        void Letter(byte b)
        {
            if (skip > 0) { skip--; return; }
            switch (look.In)
            {
                case Place.Words: bytes.Add(b); break;
                case Place.Fonts when b == ';': fonts[font] = name.ToString().Trim(); name.Clear(); break;
                case Place.Fonts: name.Append((char)b); break;
                case Place.Colors when b == ';':
                    colors.Add(red is { } r ? Color.FromArgb(255, (byte)r, (byte)green, (byte)blue) : null);
                    (red, green, blue) = (null, 0, 0);
                    break;
                case Place.WideColors when b == ';':
                    // In parts of 100000. Only this form says which red is meant.
                    static byte Part(double v) => (byte)Math.Round(Math.Clamp(v / 100000, 0, 1) * 255);
                    wide.Add(parts.Count >= 3 ? Color.FromArgb(parts.Count > 3 ? Part(parts[3]) : (byte)255, Part(parts[0]), Part(parts[1]), Part(parts[2])) : null);
                    parts.Clear();
                    break;
            }
        }

        for (int i = 0; i < file.Length;)
        {
            byte b = file[i++];
            if (b == '{') { Flush(); groups.Push(look); optional = false; continue; }
            if (b == '}')
            {
                Flush();
                if (look.In == Place.Fonts && name.Length > 0) { fonts[font] = name.ToString().Trim(); name.Clear(); }
                (skip, optional) = (0, false);
                look = groups.Count > 0 ? groups.Pop() : usual;
                continue;
            }
            if (b is (byte)'\r' or (byte)'\n') continue;
            if (b != '\\') { Letter(b); continue; }
            if (i == file.Length) break;
            byte c = file[i];
            if (!char.IsAsciiLetter((char)c))
            {
                i++;
                if (c == '\'')
                {
                    if (i + 2 <= file.Length && byte.TryParse(file.Slice(i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)) { i += 2; Letter(code); }
                    continue;
                }
                if (c == '*') { optional = true; continue; }
                if (skip > 0) { skip--; continue; }
                if (look.In != Place.Words) continue;
                Flush();
                Put(c switch { (byte)'\n' or (byte)'\r' => "\n", (byte)'~' => "\u00A0", (byte)'_' => "\u2011", (byte)'-' => "\u00AD", (byte)'{' or (byte)'}' or (byte)'\\' => ((char)c).ToString(), _ => "" });
                if (c == '\r' && i < file.Length && file[i] == '\n') i++;
                continue;
            }
            int from = i;
            while (i < file.Length && char.IsAsciiLetter((char)file[i])) i++;
            var word = Encoding.ASCII.GetString(file[from..i]);
            int sign = i;
            if (i < file.Length && file[i] == '-') i++;
            while (i < file.Length && char.IsAsciiDigit((char)file[i])) i++;
            int? value = int.TryParse(file[sign..i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
            if (value is null) i = sign;
            if (i < file.Length && file[i] == ' ') i++;
            Word(word, value);
        }
        Flush();
        return new(words.ToString(), runs);

        void Word(string word, int? value)
        {
            bool on = value != 0;
            switch (word)
            {
                case "fonttbl": look.In = Place.Fonts; optional = false; return;
                case "colortbl": look.In = Place.Colors; optional = false; return;
                case "expandedcolortbl": look.In = Place.WideColors; optional = false; return;
                case "stylesheet" or "info" or "pict" or "object" or "listtable" or "listoverridetable" or "header" or "footer" or "footnote" or "listtext" or "pntext" or "fldinst": look.In = Place.Nowhere; return;
            }
            if (optional) { optional = false; look.In = Place.Nowhere; return; }
            switch (look.In)
            {
                case Place.Nowhere: return;
                case Place.Fonts: if (word == "f") { if (name.Length > 0) fonts[font] = name.ToString().Trim(); name.Clear(); font = value ?? 0; } return;
                case Place.Colors:
                    if (word == "red") red = value ?? 0; else if (word == "green") green = value ?? 0; else if (word == "blue") blue = value ?? 0;
                    return;
                case Place.WideColors: if (word == "c" && value is { } part) parts.Add(part); return;
            }
            if (word == "u" && value is { } code)
            {
                Flush();
                Put(((char)(ushort)code).ToString());
                skip = look.AfterCode;
                return;
            }
            Flush();
            switch (word)
            {
                case "uc": look.AfterCode = Math.Max(0, value ?? 1); break;
                case "ansicpg":
                    try { page = Encoding.GetEncoding(value is > 0 and var number ? number : 1252); } catch (Exception e) when (e is ArgumentException or NotSupportedException) { }
                    break;
                case "par" or "line" or "sect" or "page": Put("\n"); break;
                case "tab": Put("\t"); break;
                case "lquote": Put("‘"); break;
                case "rquote": Put("’"); break;
                case "ldblquote": Put("“"); break;
                case "rdblquote": Put("”"); break;
                case "emdash": Put("—"); break;
                case "endash": Put("–"); break;
                case "bullet": Put("•"); break;
                case "plain": look = usual with { In = look.In, AfterCode = look.AfterCode }; break;
                case "f": look.Font = value ?? 0; break;
                case "fs": look.Size = (value ?? 24) / 2.0; break;
                // A size that is no half point comes again in thousandths of one.
                case "fsmilli": look.Size = (value ?? 12000) / 1000.0; break;
                case "b": look.Bold = on; break;
                case "i": look.Italic = on; break;
                case "ul": look.Underline = on; break;
                case "ulnone": look.Underline = false; break;
                case "strike": look.Strike = on; break;
                case "cf": look.Color = value ?? 0; break;
            }
        }
    }
}
