using ChurchPresenter.Models.Themes;

namespace ChurchPresenter.Services.Themes;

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

    private static void CollectKey(HashSet<string> seen, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;

        string trimmed = raw.Trim();
        if (trimmed.Length > 0)
            seen.Add(trimmed);
    }
}


