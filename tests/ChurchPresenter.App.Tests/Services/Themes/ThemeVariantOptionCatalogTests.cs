using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Themes;
using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Themes;

public class ThemeVariantOptionCatalogTests
{
    [Fact]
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

        options.Should().Equal(
            "Global-Alias",
            "Global-Role",
            "Title",
            "Title-Alias",
            "Title-Role",
            "Verse",
            "Verse-Alias-A",
            "Verse-Alias-B",
            "Verse-Role");

        options.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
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

        options.Should().BeEmpty();
    }

    [Fact]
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

        options.Should().OnlyHaveUniqueItems();
        options.Should().ContainSingle(option => option.Equals("title", StringComparison.OrdinalIgnoreCase));
        options.Should().Equal(again);
    }

    [Fact]
    public void Enumerate_returns_empty_for_empty_themes()
    {
        ThemeVariantOptionCatalog.Enumerate([]).Should().BeEmpty();
    }
}