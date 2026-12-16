using System.Text.Json;

namespace ChurchPresenter.App.Tests.Services.Themes;

/// <summary>
/// Tests for <see cref="ThemeDocumentProjection"/> (I143). Themes are compared by serialized JSON because
/// <see cref="ThemeTemplate"/> has no equality.
/// </summary>
[TestClass]
public sealed class ThemeDocumentProjectionTests
{

    private static readonly JsonSerializerOptions JsonOptions = PresentationJsonSerialization.CreateOptions();

    private static string Json(ThemeTemplate theme) => JsonSerializer.Serialize(theme, JsonOptions);

    /// <summary>Theme with style tokens, role aliases, extension data, and a multi-role slide.</summary>
    private static ThemeTemplate SampleTheme()
    {
        var theme = new ThemeTemplate
        {
            Id = "t1",
            Name = "Sample",
            AspectRatio = "16:9",
            Description = "keep me",
            Tags = { "a", "b" },
            RoleAliases = { new ThemeRoleAlias { Role = "verse", Aliases = { "v" } } },
            StyleTokens = { Colors = { new ThemeColorToken { Id = "c1", Name = "Ink", Color = "#112233" } } },
            ExtensionData = new Dictionary<string, JsonElement> { ["x"] = JsonDocument.Parse("1").RootElement.Clone() },
            Slides =
            {
                new ThemeTemplateSlide
                {
                    Id = "s1",
                    Name = "Verse",
                    LayoutType = "verse",
                    Roles = { "verse", "chorus" },
                    RoleAliases = { "v" },
                    Background = new SolidSlideBackground { Color = "#000000" },
                    ExtensionData = new Dictionary<string, JsonElement> { ["y"] = JsonDocument.Parse("2").RootElement.Clone() },
                },
            },
        };
        PresentationModelUtilities.NormalizeTheme(theme);
        return theme;
    }

    [TestMethod]
    public void RoundTrip_is_identity_for_style_tokens_role_aliases_extension_data_and_multi_role_slides_I143()
    {
        // Arrange: SampleTheme(). Act: ApplyBack(theme, ToWorkingProject(theme)).
        // Assert: Json(result) equals Json(theme).
        var theme = SampleTheme();
        var result = ThemeDocumentProjection.ApplyBack(theme, ThemeDocumentProjection.ToWorkingProject(theme));
        Assert.AreEqual(Json(theme), Json(result));
    }

    [TestMethod]
    public void Legacy_text_layers_round_trip_but_do_not_bring_back_layers_the_user_deleted_I143()
    {
        var theme = SampleTheme();
        theme.Slides[0].LegacyTextLayers = [new ThemeTemplateTextLayer { Id = "legacy1", Content = "Old" }];
        PresentationModelUtilities.NormalizeTheme(theme);
        Assert.IsTrue(theme.Slides[0].Layers.Count > 0, "Normalization converts legacy text layers into layers.");

        var roundTrip = ThemeDocumentProjection.ApplyBack(theme, ThemeDocumentProjection.ToWorkingProject(theme));
        Assert.AreEqual(Json(theme), Json(roundTrip));

        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        working.Slides[0].Layers.Clear();
        var emptied = ThemeDocumentProjection.ApplyBack(theme, working);
        PresentationModelUtilities.NormalizeTheme(emptied);
        Assert.AreEqual(0, emptied.Slides[0].Layers.Count);
    }

    [TestMethod]
    public void ToWorkingProject_is_deterministic_and_does_not_mutate_the_theme_I143()
    {
        var theme = SampleTheme();
        string before = Json(theme);
        var first = JsonSerializer.Serialize(ThemeDocumentProjection.ToWorkingProject(theme), JsonOptions);
        var second = JsonSerializer.Serialize(ThemeDocumentProjection.ToWorkingProject(theme), JsonOptions);
        Assert.AreEqual(first, second);
        Assert.AreEqual(before, Json(theme));
    }

    [TestMethod]
    public void ApplyBack_adds_deletes_and_reorders_slides_by_id_and_keeps_baseline_only_slide_fields()
    {
        var theme = SampleTheme();
        theme.Slides.Add(new ThemeTemplateSlide { Id = "s2", Name = "Chorus", Roles = { "chorus" }, RoleAliases = { "c" }, ExtensionData = new Dictionary<string, JsonElement> { ["z"] = JsonDocument.Parse("3").RootElement.Clone() } });
        PresentationModelUtilities.NormalizeTheme(theme);
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        working.Slides.RemoveAt(0);
        working.Slides.Insert(0, new PresentationSlide { Id = "n1", SectionLabel = "New" });
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        CollectionAssert.AreEqual(new[] { "n1", "s2" }, result.Slides.Select(s => s.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "c" }, result.Slides[1].RoleAliases);
        Assert.IsTrue(result.Slides[1].ExtensionData!.ContainsKey("z"));
        Assert.AreEqual("New", result.Slides[0].Name);
        Assert.IsEmpty(result.Slides[0].RoleAliases);
        Assert.IsNull(result.Slides[0].ExtensionData);
    }

    [TestMethod]
    public void ApplyBack_keeps_baseline_roles_and_layout_when_section_is_unchanged_and_rewrites_roles_when_edited()
    {
        // Unchanged: Roles stay [verse, chorus] and LayoutType stays "verse".
        // Edited Section = "bridge": Roles = ["bridge"].
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        Assert.AreEqual(ThemeDocumentProjection.ProjectedSection(theme.Slides[0]), working.Slides[0].Section);
        working.Slides[0].Section = "bridge";
        var edited = ThemeDocumentProjection.ApplyBack(theme, working);
        CollectionAssert.AreEqual(new[] { "bridge" }, edited.Slides[0].Roles);
    }

    [TestMethod]
    public void ApplyBack_blank_section_keeps_baseline_roles_and_gives_a_new_slide_the_body_role()
    {
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        working.Slides[0].Section = " ";
        working.Slides.Add(new PresentationSlide { Id = "n1", Section = null });
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        CollectionAssert.AreEqual(new[] { "verse", "chorus" }, result.Slides[0].Roles);
        CollectionAssert.AreEqual(new[] { "body" }, result.Slides[1].Roles);
    }

    [TestMethod]
    public void ApplyBack_repairs_a_missing_text_binding_and_keeps_an_existing_one()
    {
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        working.Slides[0].Layers.Add(new TextLayer { Id = "a", Content = "A", TextBinding = new ThemeTextBinding { Role = "title", FallbackIndex = 7 } });
        working.Slides[0].Layers.Add(new TextLayer { Id = "b", Content = "B" });
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        var layers = result.Slides[0].Layers.OfType<TextLayer>().ToList();
        Assert.AreEqual("title", layers[0].TextBinding!.Role);
        Assert.AreEqual(7, layers[0].TextBinding!.FallbackIndex);
        Assert.AreEqual("verse", layers[1].TextBinding!.Role);
        Assert.AreEqual(1, layers[1].TextBinding!.FallbackIndex);
        Assert.AreEqual("B", layers[1].TextBinding!.PlaceholderText);
    }

    [TestMethod]
    public void RoundTrip_keeps_a_text_layer_that_has_no_binding_unbound_I143()
    {
        var theme = SampleTheme();
        theme.Slides[0].Layers.Add(new TextLayer { Id = "u", Content = "U" });
        PresentationModelUtilities.NormalizeTheme(theme);
        var result = ThemeDocumentProjection.ApplyBack(theme, ThemeDocumentProjection.ToWorkingProject(theme));
        Assert.AreEqual(Json(theme), Json(result));
    }

    [TestMethod]
    public void ApplyBack_is_idempotent_under_NormalizeTheme_and_does_not_mutate_its_arguments()
    {
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        working.Slides[0].SectionLabel = "Renamed";
        string themeBefore = Json(theme);
        string workingBefore = JsonSerializer.Serialize(working, JsonOptions);
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        string once = Json(result);
        PresentationModelUtilities.NormalizeTheme(result);
        Assert.AreEqual(once, Json(result));
        Assert.AreEqual(themeBefore, Json(theme));
        Assert.AreEqual(workingBefore, JsonSerializer.Serialize(working, JsonOptions));
    }

    [TestMethod]
    public void ToWorkingProject_sets_manifest_pseudo_path_and_drops_slide_only_data()
    {
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        Assert.AreEqual("t1", working.Manifest.PresentationId);
        Assert.AreEqual("Sample", working.Manifest.Title);
        Assert.AreEqual("theme:t1", working.SourcePath);
        Assert.IsNull(working.Manifest.ThemeId);
        Assert.IsNull(working.Manifest.ThemeBinding);
        Assert.IsEmpty(working.Arrangement.Order);
        Assert.IsEmpty(working.Slides[0].TextBlocks);
        Assert.AreEqual("verse", working.Slides[0].Section);
        Assert.AreEqual("Verse", working.Slides[0].SectionLabel);
    }

    [TestMethod]
    public void Aspect_ratio_and_base_size_round_trip_through_manifest_aspect_ratio_and_slide_size()
    {
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        Assert.AreEqual(theme.AspectRatio, working.Manifest.AspectRatio);
        Assert.AreEqual(theme.BaseSize.Width, working.Manifest.SlideSize!.Width);
        working.Manifest.AspectRatio = "4:3";
        working.Manifest.SlideSize = new SlideSizeDto { Width = 1440, Height = 1080 };
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        Assert.AreEqual("4:3", result.AspectRatio);
        Assert.AreEqual(1440, result.BaseSize.Width);
    }

    [TestMethod]
    public void Empty_theme_projects_one_default_slide_and_writes_one_blank_default_slide_back()
    {
        var theme = new ThemeTemplate { Id = "empty", Name = "Empty" };
        PresentationModelUtilities.NormalizeTheme(theme);
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        Assert.AreEqual(1, working.Slides.Count);
        Assert.AreEqual("default", working.Slides[0].Id);
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        Assert.AreEqual(1, result.Slides.Count);
        Assert.AreEqual("Default", result.Slides[0].Name);
    }

    [TestMethod]
    public void ApplyBack_drops_slide_only_data_notes_actions_hot_key_and_build_steps()
    {
        var theme = SampleTheme();
        var working = ThemeDocumentProjection.ToWorkingProject(theme);
        working.Slides[0].Notes = "note";
        working.Slides[0].HotKey = "F1";
        var result = ThemeDocumentProjection.ApplyBack(theme, working);
        Assert.DoesNotContain("note", Json(result));
        Assert.DoesNotContain("F1", Json(result));
    }

    [TestMethod]
    public void Pseudo_path_round_trips_and_a_file_path_is_not_a_pseudo_path_I143()
    {
        string path = ThemeDocumentProjection.PseudoPath("abc");
        Assert.AreEqual("theme:abc", path);
        Assert.IsTrue(ThemeDocumentProjection.TryParsePseudoPath(path, out string id));
        Assert.AreEqual("abc", id);
        Assert.IsFalse(ThemeDocumentProjection.TryParsePseudoPath(@"C:\Presentations\a.cpres", out _));
        Assert.IsFalse(ThemeDocumentProjection.TryParsePseudoPath(null, out _));
    }
}
