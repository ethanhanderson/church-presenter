using System.Text;

namespace ChurchPresenter.Data;

/// <summary>
/// The words of a file that the user picked. OldEncoding is the name of the encoding when the file does not say it and is not Unicode;
/// then the app took the one of this computer, and an accent can be wrong. Empty for Unicode.
/// </summary>
public sealed record TextFile(string Text, string OldEncoding)
{
    /// <summary>The largest file: more than the whole book of Psalms. The words go into a text box, and they make the preview again at each change.</summary>
    public const int MostBytes = 512 * 1024;

    /// <summary>Reads a plain text file. A file that is too large or no text gives an InvalidDataException with a message for the user, and nothing of it is kept.</summary>
    public static TextFile Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > MostBytes) throw new InvalidDataException($"The file has {Size(stream.Length)}. The largest text is {Size(MostBytes)}.");
        // The file can grow between the look at its length and the read.
        var bytes = new byte[MostBytes + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        if (count > MostBytes) throw new InvalidDataException($"The largest text is {Size(MostBytes)}.");
        return Decode(bytes.AsSpan(0, count));
    }

    static string Size(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / 1024.0 / 1024:0.#} MB" : $"{bytes / 1024} KB";

    /// <summary>
    /// The mark at the start says the encoding. Without one, text that is good UTF-8 is UTF-8, because other text almost never is by
    /// chance. The rest is from an older program, in the code page of Windows.
    /// </summary>
    public static TextFile Decode(ReadOnlySpan<byte> bytes)
    {
        var (encoding, mark) = Marked(bytes);
        bool isOld = false;
        string text;
        try { text = encoding.GetString(bytes[mark..]); }
        catch (DecoderFallbackException) when (mark == 0 && encoding is UTF8Encoding)
        {
            isOld = true;
            encoding = CodePagesEncodingProvider.Instance.GetEncoding(0) is { CodePage: not 65001 } own ? own : CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
            text = encoding.GetString(bytes);
        }
        catch (DecoderFallbackException) { throw NoText(); }
        return new(Clean(text), isOld ? encoding.EncodingName : "");
    }

    /// <summary>The words of a text, without the marks of other programs. A text that is no plain text gives an InvalidDataException with a message for the user.</summary>
    public static string Clean(string text)
    {
        if (text.StartsWith("{\\rtf", StringComparison.Ordinal)) throw new InvalidDataException("This is a Rich Text file. Open it in a word processor, and copy the words from there.");
        if (text.StartsWith("%PDF-", StringComparison.Ordinal)) throw new InvalidDataException("This is a PDF file. Open it, and copy the words from there.");
        // Programs for slides write a line break as a vertical tab. A page break starts a slide, and old programs end a file with Ctrl+Z.
        text = text.TrimEnd('\u001A').Replace('\v', '\n').Replace("\f", "\n\n");
        if (text.Any(c => char.IsControl(c) && c is not ('\t' or '\n' or '\r' or '\u0085'))) throw NoText();
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("The file has no words.");
        return text;
    }

    static InvalidDataException NoText() => new("This is not a plain text file, or it is in an encoding that this computer does not use. Save it as UTF-8 text.");

    /// <summary>The encoding that the first bytes show, and the length of the mark. Every one refuses bytes that are not good.</summary>
    static (Encoding Encoding, int Mark) Marked(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) return (new UTF8Encoding(false, true), 3);
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0, 0])) return (new UTF32Encoding(false, false, true), 4);
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0, 0, 0xFE, 0xFF])) return (new UTF32Encoding(true, false, true), 4);
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE])) return (new UnicodeEncoding(false, false, true), 2);
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF])) return (new UnicodeEncoding(true, false, true), 2);
        // UTF-16 without a mark: every second byte of Western words is 0.
        int even = 0, odd = 0, look = Math.Min(bytes.Length, 1024) & ~1;
        for (int i = 0; i < look; i += 2) { if (bytes[i] == 0) even++; if (bytes[i + 1] == 0) odd++; }
        if (look > 0 && bytes.Length % 2 == 0 && Math.Min(even, odd) == 0 && Math.Max(even, odd) > look / 4) return (new UnicodeEncoding(even > 0, false, true), 0);
        return (new UTF8Encoding(false, true), 0);
    }
}
