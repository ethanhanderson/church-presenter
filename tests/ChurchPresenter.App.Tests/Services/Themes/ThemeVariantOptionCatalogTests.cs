using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Themes;

namespace ChurchPresenter.App.Tests.Services.Themes;

[TestClass]
public class ThemeVariantOptionCatalogTests
{
    [TestMethod]
    public void Enumerate_collects_slide_ids_roles_and_role_aliases()
    {
        List<ThemeTemplate> themes =
        [
            new ThemeTemplate
            {
                Id = "theme-1",
                Slides =
                [
                    new ThemeTemplateSlide
                    {
                        Id = "Title",
                        Roles = ["Title-Role"],
                        RoleAliases = ["Title-Alias"],
                    },
                    new ThemeTemplateSlide
                    {
                        Id = "Verse",
                        Roles = [],
                        RoleAliases = ["Verse-Alias-A", "Verse-Alias-B"],
                    },
                ],
                RoleAliases =
                [
                    new ThemeRoleAlias { Role = "Global-Role", Aliases = ["Global-Alias"] },
                ],
            },
            new ThemeTemplate
            {
                Id = "theme-2",
                Slides =
                [
                    new ThemeTemplateSlide
                    {
                        Id = "Verse",
                        Roles = ["Verse-Role"],
                        RoleAliases = [],
                    },
                ],
                RoleAliases = [],
            },
        ];

        IReadOnlyList<string> options = ThemeVariantOptionCatalog.Enumerate(themes);

        Assert.AreSequenceEqual(new string[] { "Global-Alias", "Global-Role", "Title", "Title-Alias", "Title-Role", "Verse", "Verse-Alias-A", "Verse-Alias-B", "Verse-Role" }, options);

        Assert.AreAllDistinct(options);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void Enumerate_skips_blank_keys(string? blank)
    {
        List<ThemeTemplate> themes =
        [
            new ThemeTemplate
            {
                Id = "theme-1",
                Slides =
                [
                    new ThemeTemplateSlide
                    {
                        Id = blank ?? string.Empty,
                        Roles = [blank ?? string.Empty],
                        RoleAliases = [],
                    },
                ],
                RoleAliases = [],
            },
        ];

        IReadOnlyList<string> options = ThemeVariantOptionCatalog.Enumerate(themes);

        Assert.IsEmpty(options);
    }

    [TestMethod]
    public void Enumerate_is_case_insensitive_and_deterministic()
    {
        List<ThemeTemplate> themes =
        [
            new ThemeTemplate
            {
                Id = "theme-1",
                Slides =
                [
                    new ThemeTemplateSlide
                    {
                        Id = "Title",
                        Roles = ["title-role"],
                        RoleAliases = ["TITLE"],
                    },
                ],
                RoleAliases = [],
            },
        ];

        IReadOnlyList<string> options = ThemeVariantOptionCatalog.Enumerate(themes);
        IReadOnlyList<string> again = ThemeVariantOptionCatalog.Enumerate(themes);

        Assert.AreAllDistinct(options);
        Assert.ContainsSingle(option => option.Equals("title", StringComparison.OrdinalIgnoreCase), options);
        Assert.AreSequenceEqual(again, options);
    }

    [TestMethod]
    public void Enumerate_returns_empty_for_empty_themes()
    {
        Assert.IsEmpty(ThemeVariantOptionCatalog.Enumerate([]));
    }

    [TestMethod]
    public void EnumerateWithLabels_names_slides_by_theme_and_slide_and_capitalizes_roles()
    {
        List<ThemeTemplate> themes =
        [
            new ThemeTemplate
            {
                Id = "theme-1",
                Name = "Lyrics",
                Slides =
                [
                    new ThemeTemplateSlide { Id = "0246d05923c7", Name = "Chorus", Roles = ["pre-chorus"] },
                    new ThemeTemplateSlide { Id = "fb40cc8e258e" },
                ],
            },
        ];

        IReadOnlyList<ThemeVariantOption> options = ThemeVariantOptionCatalog.EnumerateWithLabels(themes);

        Assert.AreSequenceEqual(
            new[] { new ThemeVariantOption("fb40cc8e258e", "Lyrics"), new ThemeVariantOption("0246d05923c7", "Lyrics: Chorus"), new ThemeVariantOption("pre-chorus", "Pre-chorus") },
            options);
    }
}