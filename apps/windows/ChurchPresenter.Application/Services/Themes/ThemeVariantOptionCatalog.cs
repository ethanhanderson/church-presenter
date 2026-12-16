using ChurchPresenter.Models.Themes;

namespace ChurchPresenter.Services.Themes;

/// <summary>One theme-variant option of a Looks menu: the stored key and the name the operator sees.</summary>
/// <param name="Id">Stored key: a slide id, a role, or a role alias.</param>
/// <param name="Label">Name in the menu, such as "Lyrics: Chorus" or "Pre-chorus".</param>
public sealed record ThemeVariantOption(string Id, string Label);

/// <summary>
/// Enumerates candidate theme-variant option keys for Looks dropdowns.
/// </summary>
public static class ThemeVariantOptionCatalog
{
    /// <summary>
    /// Builds a sorted, case-insensitive distinct list of theme-variant option keys
    /// extracted from all themes (slide Ids, slide Roles, slide RoleAliases, theme RoleAliases).
    /// The list is deterministic and safe to use as a dropdown ItemsSource.
    /// </summary>
    public static IReadOnlyList<string> Enumerate(IReadOnlyList<ThemeTemplate> themes)
    {
        if (themes.Count == 0)
            return Array.Empty<string>();

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (ThemeTemplate theme in themes)
        {
            foreach (ThemeTemplateSlide slide in theme.Slides)
            {
                CollectKey(seen, slide.Id);
                foreach (string role in slide.Roles)
                    CollectKey(seen, role);
                foreach (string alias in slide.RoleAliases)
                    CollectKey(seen, alias);
            }

            foreach (ThemeRoleAlias alias in theme.RoleAliases)
            {
                CollectKey(seen, alias.Role);
                foreach (string name in alias.Aliases)
                    CollectKey(seen, name);
            }
        }

        string[] sorted = seen.OrderBy(static k => k, StringComparer.OrdinalIgnoreCase).ToArray();
        return sorted;
    }

    /// <summary>Builds the options of <see cref="Enumerate"/> with the name the operator sees.</summary>
    /// <remarks>
    /// Ensures: the same keys as <see cref="Enumerate"/>, so a stored id never changes. A key that is a slide id reads
    /// "{theme name}: {slide name}" (the one name alone when the other is blank); any other key, such as a role, reads with
    /// its first letter in upper case. Sorted by label, then by key.
    /// </remarks>
    public static IReadOnlyList<ThemeVariantOption> EnumerateWithLabels(IReadOnlyList<ThemeTemplate> themes)
    {
        Dictionary<string, string> slideLabels = new(StringComparer.OrdinalIgnoreCase);
        foreach (ThemeTemplate theme in themes)
        {
            foreach (ThemeTemplateSlide slide in theme.Slides)
            {
                string? label = SlideLabel(theme, slide);
                if (label is not null && !string.IsNullOrWhiteSpace(slide.Id))
                    slideLabels.TryAdd(slide.Id.Trim(), label);
            }
        }

        return Enumerate(themes)
            .Select(key => new ThemeVariantOption(key, slideLabels.TryGetValue(key, out string? label) ? label : Capitalize(key)))
            .OrderBy(static option => option.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static option => option.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? SlideLabel(ThemeTemplate theme, ThemeTemplateSlide slide)
    {
        string themeName = theme.Name?.Trim() ?? string.Empty;
        string slideName = slide.Name?.Trim() ?? string.Empty;
        if (themeName.Length > 0 && slideName.Length > 0)
            return $"{themeName}: {slideName}";

        string single = themeName.Length > 0 ? themeName : slideName;
        return single.Length > 0 ? single : null;
    }

    private static string Capitalize(string key) => char.ToUpperInvariant(key[0]) + key[1..];

    private static void CollectKey(HashSet<string> seen, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;

        string trimmed = raw.Trim();
        if (trimmed.Length > 0)
            seen.Add(trimmed);
    }
}


