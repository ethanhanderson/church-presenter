using System.Text.RegularExpressions;

namespace ChurchPresenter.Data;

/// <summary>
/// A song of ProPresenter 7 or later as a song that is in no list yet: its words, groups, arrangements, looks, notes and CCLI details. The file is not
/// trusted: it can only give content. It needs no ProPresenter, and nothing outside of the file is read, so its media are left out and named in the notes.
/// </summary>
/// <param name="Notes">What is not here, or not the same here.</param>
/// <param name="Fonts">The fonts that the slides name.</param>
/// <param name="Groups">The groups that the file names, each once, with the color and the key that it gives them.</param>
public sealed record ProPresenterFile(ServiceItem Item, IReadOnlyList<ImportNote> Notes, IReadOnlyList<string> Fonts, IReadOnlyList<SlideGroup> Groups)
{
    public const string Extension = ".pro";
    /// <summary>A song is some 30 KB. A file of this size is none.</summary>
    const long Largest = 64L << 20;

    public static bool IsOne(string path) => Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);
    /// <summary>A theme is a file with the name Theme and no ending, in a folder with the name of the theme.</summary>
    public static bool IsTheme(string path) => Path.GetFileName(path) == "Theme" && new FileInfo(path).Length <= Largest;

    /// <summary>Reads a file. A file that is no good gives an IOException with a message for the user.</summary>
    public static ProPresenterFile Read(string path, ItemKind kind = ItemKind.Song) =>
        Open(path, data => new ProPresenterReader().Song(data, Path.GetFileNameWithoutExtension(path).Trim(), kind));

    /// <summary>Reads a theme. Its name is the one of its folder.</summary>
    public static (Theme Theme, IReadOnlyList<string> Fonts) ReadTheme(string path) =>
        Open(path, data => new ProPresenterReader().Theme(data, Path.GetFileName(Path.GetDirectoryName(path)) ?? ""));

    static T Open<T>(string path, Func<ProtoMessage, T> read)
    {
        if (new FileInfo(path).Length > Largest) throw new ProPresenterError("This file is too large for a song.");
        try { return read(new(File.ReadAllBytes(path))); }
        catch (InvalidDataException) { throw new ProPresenterError("This is not a file of ProPresenter 7 or later, or it is damaged."); }
    }
}

/// <summary>What is wrong with a file, in words for the user.</summary>
sealed class ProPresenterError(string message) : IOException(message);

/// <summary>A font by the name that one file of it has, such as "TimesNewRomanPS-BoldItalicMT".</summary>
sealed partial record FontFace(string Family, int Weight, bool Italic)
{
    static readonly (string Name, int Weight)[] Weights =
    [
        ("extralight", 200), ("ultralight", 200), ("semibold", 600), ("demibold", 600), ("extrabold", 800), ("ultrabold", 800), ("thin", 100), ("light", 300), ("regular", 400), ("roman", 400),
        ("medium", 500), ("demi", 600), ("bold", 700), ("heavy", 800), ("black", 900),
    ];

    /// <param name="family">The name of the family when the file says it, else empty.</param>
    /// <param name="bold">The text is bold. It counts when the name says no weight.</param>
    public static FontFace Of(string name, string family, bool bold, bool italic)
    {
        int cut = name.IndexOf('-');
        var (root, style) = cut > 0 ? (name[..cut], name[(cut + 1)..].ToLowerInvariant()) : (name, "");
        var found = Array.Find(Weights, w => style.Contains(w.Name));
        // "Georgia Medium" is a family of its own only in old programs; here the weight says it.
        if (family.Length == 0) family = cut > 0 || !name.Contains(' ') ? Words().Replace(Foundry().Replace(root, ""), " ") : name;
        // The text says bold for a face such as Medium in no program, so a bold text with the regular face has the bold one.
        return new(family, found.Weight is 0 or 400 ? bold ? 700 : 400 : found.Weight, italic || style.Contains("italic") || style.Contains("oblique"));
    }

    [GeneratedRegex("(PS)?MT$|PS$")] private static partial Regex Foundry();
    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")] private static partial Regex Words();
}
