namespace ChurchPresenter.Onboarding.Flow;

/// <summary>Folder checks and suggestions for the workspace step. Reads the disk; never writes.</summary>
public static class OnboardingFolders
{
    /// <summary>Suggests an empty folder for a joined workspace.</summary>
    /// <remarks>
    /// Requires: <paramref name="documentsDirectory"/> is rooted.
    /// Ensures: returns <c>{documents}\Church Presenter - {name}</c> with characters invalid in a file name removed (a blank name gives
    /// "Cloud workspace"); when that folder exists and is not empty, adds " (2)", " (3)", and so on until the folder is missing or empty.
    /// The result is never inside <paramref name="activeRoot"/>.
    /// </remarks>
    public static string SuggestJoinFolder(string documentsDirectory, string workspaceName, string activeRoot)
    {
        ArgumentNullException.ThrowIfNull(documentsDirectory);
        ArgumentNullException.ThrowIfNull(workspaceName);
        ArgumentNullException.ThrowIfNull(activeRoot);
        if (!Path.IsPathRooted(documentsDirectory))
            throw new ArgumentException("The documents folder must be a rooted path.", nameof(documentsDirectory));

        var baseDirectory = BaseDirectoryOutside(documentsDirectory, activeRoot);
        var baseName = $"Church Presenter - {SafeName(workspaceName)}";
        var candidate = Path.Combine(baseDirectory, baseName);
        for (var number = 2; !IsUsable(candidate, activeRoot); number++)
            candidate = Path.Combine(baseDirectory, $"{baseName} ({number})");

        return candidate;
    }

    /// <summary>True when <paramref name="path"/> is a rooted, well-formed path. False for blank or relative text.</summary>
    public static bool IsValidRootedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return false;

        try
        {
            var full = Path.GetFullPath(path);
            var rest = full[(Path.GetPathRoot(full)?.Length ?? 0)..];
            return path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && rest.IndexOfAny(['*', '?', '<', '>', '|', '"']) < 0;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>True when the folder does not exist, or exists with no files and no folders.</summary>
    /// <remarks>Ensures: false for an invalid path or an access fault.</remarks>
    public static bool IsEmptyOrMissing(string path)
    {
        if (!IsValidRootedPath(path))
            return false;

        try
        {
            if (File.Exists(path))
                return false;

            return !Directory.Exists(path) || !Directory.EnumerateFileSystemEntries(path).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>True when <paramref name="path"/> equals, is inside, or contains any of <paramref name="knownRoots"/>.</summary>
    /// <remarks>Ensures: case-insensitive, separator-normalized comparison of full paths.</remarks>
    public static bool OverlapsAny(string path, IEnumerable<string> knownRoots)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(knownRoots);
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var candidate = WithSeparator(path);
        foreach (var root in knownRoots.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            var known = WithSeparator(root);
            if (candidate.StartsWith(known, StringComparison.OrdinalIgnoreCase) || known.StartsWith(candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static string WithSeparator(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }

    private static string BaseDirectoryOutside(string documentsDirectory, string activeRoot)
    {
        if (string.IsNullOrWhiteSpace(activeRoot) || !OverlapsAny(documentsDirectory, [activeRoot]))
            return documentsDirectory;

        // The documents folder sits inside the library, so use the folder that holds the library instead.
        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(activeRoot))) ?? documentsDirectory;
    }

    private static bool IsUsable(string candidate, string activeRoot) =>
        IsEmptyOrMissing(candidate) && (string.IsNullOrWhiteSpace(activeRoot) || !OverlapsAny(candidate, [activeRoot]));

    private static string SafeName(string workspaceName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = string.Concat(workspaceName.Where(c => Array.IndexOf(invalid, c) < 0)).Trim().TrimEnd('.', ' ');
        return cleaned.Length == 0 ? "Cloud workspace" : cleaned;
    }
}
