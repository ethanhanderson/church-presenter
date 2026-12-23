using System.Text;

namespace ChurchPresenter.Storage;

/// <summary>
/// The folders of one library. Everything the library owns is under <see cref="Root"/>, and the database stores paths
/// relative to it, so the whole folder can move to another disk or PC.
/// </summary>
public sealed class LibraryPaths
{
    /// <summary>An environment variable that names another library folder. The --data argument wins over it.</summary>
    public const string Variable = "CHURCHPRESENTER_DATA";

    public LibraryPaths(string root) => Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public string Root { get; }
    public string Database => Path.Combine(Root, "library.db");
    public string Lock => Path.Combine(Root, "library.lock");
    public string Backups => Path.Combine(Root, "Backups");
    public string Damaged => Path.Combine(Root, "Damaged");
    public string Cache => Path.Combine(Root, "Cache");

    // Relative names, as the database stores them.
    public const string Media = "Media", Trash = "Trash", Incoming = "Incoming";

    /// <summary>
    /// The library folder: the --data argument, else the variable, else "ChurchPresenter Library" in the user's local app
    /// data. "ChurchPresenter" there belongs to an earlier version of the app, so this one does not use it.
    /// </summary>
    public static LibraryPaths Resolve(string[] args)
    {
        int at = Array.IndexOf(args, "--data");
        if (at >= 0 && at + 1 < args.Length) return new(args[at + 1]);
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } folder) return new(folder);
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChurchPresenter Library"));
    }

    /// <summary>
    /// The full path of a stored relative path. Ensures: the result is inside <see cref="Root"/>; a path that leaves it throws,
    /// so a damaged row cannot make the app touch a file that is not its own.
    /// </summary>
    public string Full(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Root, relative));
        if (relative.Length == 0 || !full.StartsWith(Path.EndsInDirectorySeparator(Root) ? Root : Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The path \"{relative}\" is not in the library folder.");
        return full;
    }

    static readonly HashSet<char> Bad = [.. Path.GetInvalidFileNameChars(), '%'];
    static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    /// <summary>
    /// A library name as a file or folder name. Ensures: Windows accepts it, it has no separator, and it is at most 100
    /// characters, so a long name does not make a path that other apps cannot open.
    /// </summary>
    public static string FileName(string name)
    {
        var text = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormC)) text.Append(Bad.Contains(c) || char.IsControl(c) ? '-' : c);
        var clean = text.ToString().Trim().TrimEnd('.', ' ');
        if (clean.Length > 100) clean = clean[..(char.IsHighSurrogate(clean[99]) ? 99 : 100)].TrimEnd('.', ' ');
        if (clean.Length == 0) return "Untitled";
        return Reserved.Contains(clean.Split('.')[0].TrimEnd(), StringComparer.OrdinalIgnoreCase) ? "_" + clean : clean;
    }
}
