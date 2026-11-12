namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// Name rules for catalog sources. <c>ContentNaming</c> only resolves disk path collisions, so the in-memory
/// display names use the same <c>_2</c>, <c>_3</c> convention here (LIB-007, LIB-045).
/// </summary>
internal static class SidebarNaming
{
    /// <summary>Returns <paramref name="name"/> or the name with <c>_2</c>, <c>_3</c>, … when another source has it.</summary>
    public static string Unique(string name, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(name))
            return name;

        for (var counter = 2; ; counter++)
        {
            var candidate = $"{name}_{counter}";
            if (!used.Contains(candidate))
                return candidate;
        }
    }

    /// <summary>Returns "New Playlist", then "New Playlist 2", "New Playlist 3", … (LIB-056).</summary>
    public static string Default(string baseName, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(baseName))
            return baseName;

        for (var counter = 2; ; counter++)
        {
            var candidate = $"{baseName} {counter}";
            if (!used.Contains(candidate))
                return candidate;
        }
    }

    /// <summary>Returns "Name Copy", then "Name Copy 2", … The pattern matches the existing playlist duplicate.</summary>
    public static string Copy(string sourceName, IEnumerable<string> taken, string fallbackName)
    {
        var baseName = string.IsNullOrWhiteSpace(sourceName) ? fallbackName : sourceName.Trim();
        return Default($"{baseName} Copy", taken);
    }

    /// <summary>
    /// Resolves a requested name. Blank means "use the default" for create commands, and the result is made unique.
    /// Returns null when the name is blank and <paramref name="allowDefault"/> is false.
    /// </summary>
    public static string? Resolve(string? requested, string defaultBase, IEnumerable<string> taken, bool allowDefault)
    {
        var trimmed = requested?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return allowDefault ? Default(defaultBase, taken) : null;

        return Unique(trimmed, taken);
    }
}
