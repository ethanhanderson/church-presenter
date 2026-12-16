using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Documents;

[TestClass]
public sealed class PresentationProjectPersistenceTests
{
    [TestMethod]
    public async Task PresentationProjectService_save_and_open_round_trips_typed_slides_and_embedded_themes()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var service = new PresentationProjectService(
            paths,
            cpres,
            NullLogger<PresentationProjectService>.Instance);

        var textLayer = new TextLayer
        {
            Id = "text-1",
            Name = "Lyrics",
            Content = "Hello church",
            Transform = new LayerTransformModel
            {
                X = 120,
                Y = 240,
                Width = 1680,
                Height = 320,
                Rotation = 0,
                Opacity = 1,
            },
            Style = PresentationModelUtilities.CreateDefaultTextStyle(),
            Fills =
            [
                new LayerFillModel
                {
                    Id = "fill-1",
                    Color = "#FFFFFF",
                    Opacity = 1,
                    Enabled = true,
                },
            ],
        };

        var shapeLayer = new ShapeLayer
        {
            Id = "shape-1",
            Name = "Accent",
            ShapeType = "rectangle",
            Transform = new LayerTransformModel
            {
                X = 80,
                Y = 880,
                Width = 1760,
                Height = 96,
                Rotation = 0,
                Opacity = 0.9,
            },
            Style = new ShapeStyleModel
            {
                Fill = "#112233",
                FillOpacity = 0.8,
                Stroke = "#445566",
                StrokeOpacity = 0.9,
                StrokeWidth = 4,
                CornerRadius = 12,
            },
            Fills =
            [
                new LayerFillModel
                {
                    Id = "shape-fill-1",
                    Color = "#112233",
                    Opacity = 0.8,
                    Enabled = true,
                },
            ],
            Strokes =
            [
                new LayerStrokeModel
                {
                    Id = "shape-stroke-1",
                    Color = "#445566",
                    Opacity = 0.9,
                    Width = 4,
                    Position = "inside",
                    Sides = "all",
                    Enabled = true,
                },
            ],
        };

        var themeLayer = new TextLayer
        {
            Id = "theme-text-1",
            Name = "Theme Text",
            Content = "Theme Preview",
            Transform = new LayerTransformModel
            {
                X = 100,
                Y = 120,
                Width = 1720,
                Height = 220,
                Rotation = 0,
                Opacity = 1,
            },
            Style = PresentationModelUtilities.CreateDefaultTextStyle(),
        };

        var project = new PresentationProject
        {
            Manifest = new PresentationManifest
            {
                PresentationId = "fixture-presentation",
                Title = "Fixture Presentation",
                CreatedAt = "2026-01-01T00:00:00.000Z",
                UpdatedAt = "2026-01-01T00:00:00.000Z",
                AspectRatio = "16:9",
                OutputScaleMode = "fill",
                SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 },
            },
            Slides =
            [
                new PresentationSlide
                {
                    Id = "slide-1",
                    Type = "song",
                    Section = "verse",
                    SectionLabel = "Verse 1",
                    Disabled = true,
                    HotKey = "F2",
                    GoToNextTimerId = "timer-1",
                    Background = new VideoSlideBackground
                    {
                        MediaId = "video-1",
                        Fit = "cover",
                        Loop = true,
                        Muted = true,
                        Opacity = 0.75,
                    },
                    Layers = [textLayer, shapeLayer],
                    MediaCues =
                    [
                        new SlideMediaCue
                        {
                            Id = "cue-1",
                            MediaId = "overlay-1",
                            MediaType = "video",
                            DisplayName = "Walk In",
                            Target = "mediaOverlay",
                            Fit = "contain",
                            Loop = true,
                            Muted = false,
                            Autoplay = true,
                        },
                    ],
                    Actions =
                    [
                        new SlideActionDefinition
                        {
                            Id = "action-1",
                            Type = "clearMedia",
                            Label = "Clear Media",
                        },
                    ],
                },
            ],
            Arrangement = new PresentationArrangement
            {
                Order = ["slide-1"],
            },
            EmbeddedThemes =
            [
                new BundleThemeEntry
                {
                    FileName = "themes/main-theme.json",
                    Template = new ThemeTemplate
                    {
                        Id = "theme-1",
                        Name = "Main Theme",
                        CreatedAt = "2026-01-01T00:00:00.000Z",
                        UpdatedAt = "2026-01-01T00:00:00.000Z",
                        AspectRatio = "16:9",
                        BaseSize = new SlideSizeDto { Width = 1920, Height = 1080 },
                        Slides =
                        [
                            new ThemeTemplateSlide
                            {
                                Id = "theme-slide-1",
                                Name = "Verse Theme",
                                LayoutType = "song",
                                Background = new SolidSlideBackground { Color = "#000000" },
                                Layers = [themeLayer],
                                MediaCues = [],
                            },
                        ],
                    },
                },
            ],
        };

        service.Save(project, Path.Combine("presentations", "fixture.cpres"));

        var reopened = service.Open(Path.Combine("presentations", "fixture.cpres"));

        Assert.AreEqual(Path.Combine(root, "presentations", "fixture.cpres"), reopened.SourcePath);
        Assert.AreEqual("Fixture Presentation", reopened.Manifest.Title);
        Assert.AreEqual("fill", reopened.Manifest.OutputScaleMode);
        Assert.ContainsSingle(reopened.Slides);
        Assert.AreEqual("Verse 1", reopened.Slides[0].SectionLabel);
        Assert.IsTrue(reopened.Slides[0].Disabled);
        Assert.AreEqual("F2", reopened.Slides[0].HotKey);
        Assert.AreEqual("timer-1", reopened.Slides[0].GoToNextTimerId);
        Assert.ContainsSingle(reopened.Slides[0].Actions);
        Assert.AreEqual("clearMedia", reopened.Slides[0].Actions[0].Type);
        Assert.IsExactInstanceOfType<VideoSlideBackground>(reopened.Slides[0].Background);
        Assert.AreEqual("video-1", ((VideoSlideBackground)reopened.Slides[0].Background!).MediaId);
        Assert.ContainsSingle(reopened.Slides[0].MediaCues);
        Assert.AreEqual("Walk In", reopened.Slides[0].MediaCues[0].DisplayName);
        Assert.AreEqual("mediaOverlay", reopened.Slides[0].MediaCues[0].Target);
        Assert.HasCount(2, reopened.Slides[0].Layers);
        Assert.AreEqual("Hello church", reopened.Slides[0].Layers.OfType<TextLayer>().Single().Content);
        Assert.ContainsSingle(reopened.Slides[0].TextBlocks);
        Assert.AreEqual("Hello church", reopened.Slides[0].TextBlocks[0].Text);
        Assert.AreEqual("text-1", reopened.Slides[0].TextBlocks[0].SourceLayerId);
        Assert.AreEqual("#112233", reopened.Slides[0].Layers.OfType<ShapeLayer>().Single().Style.Fill);
        Assert.IsTrue(Sequences.ContainsInOrder(reopened.Arrangement.Order, ["slide-1"]));
        Assert.ContainsSingle(reopened.EmbeddedThemes);
        var embeddedTemplate = reopened.EmbeddedThemes[0].Template;
        Assert.IsNotNull(embeddedTemplate);
        Assert.AreEqual("Main Theme", embeddedTemplate!.Name);
        Assert.ContainsSingle(embeddedTemplate.Slides);
        Assert.AreEqual("Theme Preview", embeddedTemplate.Slides[0].Layers.OfType<TextLayer>().Single().Content);
    }

    [TestMethod]
    public async Task PresentationProjectService_open_migrates_legacy_text_layers_to_raw_text_blocks()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var service = new PresentationProjectService(
            paths,
            cpres,
            NullLogger<PresentationProjectService>.Instance);

        var project = new PresentationProject
        {
            Manifest = new PresentationManifest
            {
                PresentationId = "legacy-text",
                Title = "Legacy Text",
                AspectRatio = "16:9",
            },
            Slides =
            [
                new PresentationSlide
                {
                    Id = "slide-1",
                    Type = "song",
                    Section = "verse",
                    Layers =
                    [
                        new TextLayer
                        {
                            Id = "legacy-text-1",
                            Name = "Lyrics",
                            Content = "Raw migrated text",
                            Style = PresentationModelUtilities.CreateDefaultTextStyle(),
                        },
                    ],
                },
            ],
            Arrangement = new PresentationArrangement { Order = ["slide-1"] },
        };

        service.Save(project, Path.Combine("presentations", "legacy-text.cpres"));
        var reopened = service.Open(Path.Combine("presentations", "legacy-text.cpres"));

        Assert.ContainsSingle(reopened.Slides[0].TextBlocks);
        Assert.AreEqual("verse", reopened.Slides[0].TextBlocks[0].Role);
        Assert.AreEqual("Raw migrated text", reopened.Slides[0].TextBlocks[0].Text);
        Assert.IsNotNull(reopened.Slides[0].Layers.OfType<TextLayer>().Single().TextBinding);
        Assert.AreEqual(reopened.Slides[0].TextBlocks[0].Id, reopened.Slides[0].Layers.OfType<TextLayer>().Single().TextBinding!.TextBlockId);
    }

    [TestMethod]
    public async Task ThemeLibraryService_save_and_load_round_trips_templates()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var service = new ThemeLibraryService(
            paths,
            NullLogger<ThemeLibraryService>.Instance);

        var themes = new[]
        {
            new ThemeTemplate
            {
                Id = "theme-1",
                Name = "Song Theme",
                Version = "theme-version-1",
                Description = "Theme for song slides",
                Tags = ["song", "lyrics"],
                CreatedAt = "2026-01-01T00:00:00.000Z",
                UpdatedAt = "2026-01-01T00:00:00.000Z",
                AspectRatio = "16:9",
                BaseSize = new SlideSizeDto { Width = 1920, Height = 1080 },
                SupportedAspectRatios = ["16:9"],
                RoleAliases =
                [
                    new ThemeRoleAlias
                    {
                        Role = "verse",
                        Aliases = ["v", "lyrics"],
                    },
                ],
                Slides =
                [
                    new ThemeTemplateSlide
                    {
                        Id = "theme-slide-1",
                        Name = "Verse",
                        LayoutType = "song",
                        Roles = ["verse"],
                        Background = new SolidSlideBackground { Color = "#050505" },
                        Layers =
                        [
                            new TextLayer
                            {
                                Id = "theme-text-1",
                                Name = "Lyrics",
                                Content = "Amazing grace",
                                TextBinding = new ThemeTextBinding { Role = "verse", FallbackIndex = 0 },
                                Transform = new LayerTransformModel
                                {
                                    X = 120,
                                    Y = 200,
                                    Width = 1680,
                                    Height = 280,
                                    Rotation = 0,
                                    Opacity = 1,
                                },
                                Style = PresentationModelUtilities.CreateDefaultTextStyle(),
                            },
                        ],
                        MediaCues = [],
                    },
                ],
            },
        };

        await service.SaveAsync(themes);

        var reopened = await service.LoadAsync();

        Assert.ContainsSingle(reopened);
        Assert.AreEqual("Song Theme", reopened[0].Name);
        Assert.AreEqual("theme-version-1", reopened[0].Version);
        Assert.Contains("lyrics", reopened[0].Tags);
        Assert.ContainsSingle(alias => alias.Role == "verse", reopened[0].RoleAliases);
        Assert.ContainsSingle(reopened[0].Slides);
        Assert.Contains("verse", reopened[0].Slides[0].Roles);
        Assert.AreEqual("#050505", Assert.IsExactInstanceOfType<SolidSlideBackground>(reopened[0].Slides[0].Background).Color);
        Assert.AreEqual("Amazing grace", reopened[0].Slides[0].Layers.OfType<TextLayer>().Single().Content);
        Assert.AreEqual("verse", reopened[0].Slides[0].Layers.OfType<TextLayer>().Single().TextBinding!.Role);
        Assert.IsTrue(File.Exists(paths.GetThemesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetThemeFilePath("theme-1")));

        var reopenedSingle = await service.LoadThemeAsync("theme-1");
        Assert.AreEqual("Song Theme", reopenedSingle!.Name);
    }

    [TestMethod]
    public void ThemeResolutionService_resolves_linked_slide_by_role_mapping()
    {
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest
            {
                PresentationId = "theme-resolution",
                ThemeBinding = new PresentationThemeBinding
                {
                    ThemeId = "theme-1",
                    ThemeVersion = "1",
                    RoleMappings =
                    [
                        new ThemeRoleMapping
                        {
                            SlideRole = "verse",
                            ThemeSlideId = "theme-verse",
                        },
                    ],
                },
            },
            Slides =
            [
                new PresentationSlide
                {
                    Id = "slide-1",
                    Section = "verse",
                    TextBlocks = [PresentationModelUtilities.CreateTextBlock("Verse text", "verse")],
                },
            ],
            EmbeddedThemes =
            [
                new BundleThemeEntry
                {
                    FileName = "themes/theme-1.json",
                    Template = new ThemeTemplate
                    {
                        Id = "theme-1",
                        Version = "1",
                        Slides =
                        [
                            new ThemeTemplateSlide
                            {
                                Id = "theme-verse",
                                Name = "Verse",
                                LayoutType = "verse",
                                Layers =
                                [
                                    new TextLayer
                                    {
                                        Id = "theme-text",
                                        Content = "Placeholder",
                                        TextBinding = new ThemeTextBinding { Role = "verse" },
                                    },
                                ],
                            },
                        ],
                    },
                },
            ],
        };
        PresentationModelUtilities.NormalizeProject(project);

        var result = new ThemeResolutionService().ResolveThemeSlide(project, project.Slides[0]);

        Assert.IsTrue(result.IsResolved);
        Assert.AreEqual("theme-verse", result.ThemeSlide!.Id);
    }

    [TestMethod]
    public void ThemeResolutionService_maps_verse_and_chorus_groups_and_follows_group_change()
    {
        var theme = new ThemeTemplate
        {
            Id = "theme-song",
            Version = "1",
            Slides =
            [
                new ThemeTemplateSlide
                {
                    Id = "theme-verse",
                    Name = "Verse",
                    Roles = ["verse"],
                    Layers = [PresentationModelUtilities.CreateTextLayer("Verse placeholder")],
                },
                new ThemeTemplateSlide
                {
                    Id = "theme-chorus",
                    Name = "Chorus",
                    Roles = ["chorus"],
                    Layers = [PresentationModelUtilities.CreateTextLayer("Chorus placeholder")],
                },
            ],
        };
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest { PresentationId = "group-map" },
            Slides =
            [
                new PresentationSlide
                {
                    Id = "slide-verse",
                    Section = "verse",
                    TextBlocks = [PresentationModelUtilities.CreateTextBlock("Amazing grace", "verse")],
                },
                new PresentationSlide
                {
                    Id = "slide-chorus",
                    Section = "chorus",
                    TextBlocks = [PresentationModelUtilities.CreateTextBlock("How sweet the sound", "chorus")],
                },
            ],
        };

        new ThemeApplicationService().ApplyLinkedThemeToPresentation(project, theme);
        PresentationModelUtilities.NormalizeProject(project);
        var resolver = new ThemeResolutionService();

        Assert.AreEqual("theme-verse", resolver.ResolveThemeSlide(project, project.Slides[0]).ThemeSlide!.Id);
        Assert.AreEqual("theme-chorus", resolver.ResolveThemeSlide(project, project.Slides[1]).ThemeSlide!.Id);
        Assert.AreEqual("Amazing grace", project.Slides[0].TextBlocks[0].Text);
        Assert.IsNull(project.Slides[0].ThemeBinding);

        project.Slides[0].Section = "chorus";
        project.Slides[0].SectionLabel = "Chorus";
        Assert.AreEqual("theme-chorus", resolver.ResolveThemeSlide(project, project.Slides[0]).ThemeSlide!.Id);
        Assert.AreEqual("theme-song", project.Manifest.ThemeId);
    }

    [TestMethod]
    public void ThemeApplicationService_apply_linked_theme_embeds_snapshot_and_tracks_source_version()
    {
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest { PresentationId = "apply-theme" },
            Slides = [PresentationModelUtilities.CreateSlide(type: "song", content: "Lyrics", section: "verse")],
        };
        var theme = new ThemeTemplate
        {
            Id = "theme-1",
            Version = "source-v1",
            Name = "Song Theme",
            Slides =
            [
                new ThemeTemplateSlide
                {
                    Id = "theme-verse",
                    LayoutType = "verse",
                    Layers = [PresentationModelUtilities.CreateTextLayer("Placeholder")],
                },
            ],
        };

        new ThemeApplicationService().ApplyLinkedTheme(project, project.Slides[0], theme, theme.Slides[0]);

        Assert.IsNotNull(project.Slides[0].ThemeBinding);
        Assert.AreEqual(ThemeBindingModes.Linked, project.Slides[0].ThemeBinding!.Mode);
        Assert.AreEqual("source-v1", project.Slides[0].ThemeBinding!.ThemeVersion);
        Assert.ContainsSingle(entry => entry.Template != null && entry.Template.Id == "theme-1", project.EmbeddedThemes);
    }

    [TestMethod]
    public void NormalizeProject_defaults_output_scale_mode_to_fit()
    {
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest
            {
                AspectRatio = "16:9",
                OutputScaleMode = string.Empty,
            },
            Slides = [],
        };

        PresentationModelUtilities.NormalizeProject(project);

        Assert.AreEqual(PresentationModelUtilities.DefaultOutputScaleMode, project.Manifest.OutputScaleMode);
    }

    // ── New arrangement / auto-advance / transition persistence tests ────────

    [TestMethod]
    public async Task PresentationProjectService_round_trips_named_arrangements_and_active_arrangement()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var service = new PresentationProjectService(
            paths, cpres, NullLogger<PresentationProjectService>.Instance);

        var project = BuildTwoGroupProject("arr-test");

        // Build section groups and add a custom arrangement.
        PresentationModelUtilities.ReconcileArrangement(project);
        var chorusGroup = project.Arrangement.Sections.First(g => g.Section == "chorus");

        var customArr = new NamedArrangement
        {
            Id = "custom-1",
            Name = "Short Version",
            IsNatural = false,
            Groups =
            [
                new ArrangementGroupRef { SectionGroupId = chorusGroup.Id },
                new ArrangementGroupRef { SectionGroupId = chorusGroup.Id },
            ],
        };
        project.Arrangement.Arrangements.Add(customArr);
        project.Arrangement.ActiveArrangementId = "custom-1";

        service.Save(project, Path.Combine("presentations", "arr-test.cpres"));
        var reopened = service.Open(Path.Combine("presentations", "arr-test.cpres"));

        Assert.AreEqual("custom-1", reopened.Arrangement.ActiveArrangementId);
        Assert.IsGreaterThanOrEqualTo(2, reopened.Arrangement.Arrangements.Count());

        var saved = reopened.Arrangement.Arrangements.First(a => a.Id == "custom-1");
        Assert.AreEqual("Short Version", saved.Name);
        Assert.IsFalse(saved.IsNatural);
        Assert.HasCount(2, saved.Groups, "the chorus is referenced twice so it appears twice in the arrangement");
        Assert.IsNotEmpty(saved.Groups);
        Assert.IsTrue(saved.Groups.All(r => r.SectionGroupId == chorusGroup.Id));
    }

    [TestMethod]
    public async Task PresentationProjectService_round_trips_auto_advance_seconds()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var service = new PresentationProjectService(
            paths, cpres, NullLogger<PresentationProjectService>.Instance);

        var project = BuildTwoGroupProject("aa-test");
        project.Arrangement.AutoAdvanceSeconds = 10;

        service.Save(project, Path.Combine("presentations", "aa-test.cpres"));
        var reopened = service.Open(Path.Combine("presentations", "aa-test.cpres"));

        Assert.AreEqual(10, reopened.Arrangement.AutoAdvanceSeconds);
    }

    [TestMethod]
    public async Task PresentationProjectService_round_trips_default_transition()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var service = new PresentationProjectService(
            paths, cpres, NullLogger<PresentationProjectService>.Instance);

        var project = BuildTwoGroupProject("tr-test");
        project.Arrangement.DefaultTransition = new SlideTransition
        {
            Type = "fade",
            Duration = 600,
            Parameters = new Dictionary<string, string> { ["direction"] = "fromLeft" },
        };

        service.Save(project, Path.Combine("presentations", "tr-test.cpres"));
        var reopened = service.Open(Path.Combine("presentations", "tr-test.cpres"));

        Assert.IsNotNull(reopened.Arrangement.DefaultTransition);
        Assert.AreEqual("fade", reopened.Arrangement.DefaultTransition!.Type);
        Assert.AreEqual(600, reopened.Arrangement.DefaultTransition.Duration);
        Assert.AreEqual("fromLeft", reopened.Arrangement.DefaultTransition.GetParameter("direction", "fromRight"));
    }

    [TestMethod]
    public void ReconcileArrangement_preserves_stable_group_ids_across_calls()
    {
        var project = BuildTwoGroupProject("reconcile-test");
        PresentationModelUtilities.ReconcileArrangement(project);

        var firstVerseId = project.Arrangement.Sections.First(g => g.Section == "verse").Id;

        // Simulate a slide mutation → reconcile again.
        PresentationModelUtilities.ReconcileArrangement(project);

        var secondVerseId = project.Arrangement.Sections.First(g => g.Section == "verse").Id;

        Assert.AreEqual(secondVerseId, firstVerseId, "group IDs must remain stable so custom arrangements keep their references");
    }

    [TestMethod]
    public void ReconcileArrangement_creates_natural_arrangement_entry()
    {
        var project = BuildTwoGroupProject("natural-arr");
        PresentationModelUtilities.ReconcileArrangement(project);

        var natural = project.Arrangement.Arrangements.FirstOrDefault(a => a.IsNatural);

        Assert.IsNotNull(natural);
        Assert.AreEqual("Master", natural!.Name);
        Assert.HasCount(project.Arrangement.Sections.Count, natural.Groups);
    }

    [TestMethod]
    public void BuildPlaybackSequence_natural_order_equals_slide_order()
    {
        var project = BuildTwoGroupProject("seq-natural");
        PresentationModelUtilities.ReconcileArrangement(project);

        var seq = PresentationModelUtilities.BuildPlaybackSequence(project);

        Assert.IsTrue(Sequences.ContainsInOrder(seq.Instances.Select(i => i.SlideId), project.Slides.Select(s => s.Id)));
    }

    [TestMethod]
    public void BuildPlaybackSequence_repeated_group_produces_distinct_instance_keys()
    {
        var project = BuildTwoGroupProject("seq-repeat");
        PresentationModelUtilities.ReconcileArrangement(project);

        var chorusGroup = project.Arrangement.Sections.First(g => g.Section == "chorus");

        // Custom arrangement: chorus, verse, chorus (chorus repeated)
        var verseGroup = project.Arrangement.Sections.First(g => g.Section == "verse");
        var customArr = new NamedArrangement
        {
            Id = "repeat-arr",
            Name = "Repeat Chorus",
            IsNatural = false,
            Groups =
            [
                new ArrangementGroupRef { SectionGroupId = chorusGroup.Id },
                new ArrangementGroupRef { SectionGroupId = verseGroup.Id },
                new ArrangementGroupRef { SectionGroupId = chorusGroup.Id },
            ],
        };
        project.Arrangement.Arrangements.Add(customArr);
        project.Arrangement.ActiveArrangementId = "repeat-arr";

        var seq = PresentationModelUtilities.BuildPlaybackSequence(project);

        // Total count: chorusSlides × 2 + verseSlides × 1
        var chorusSlideCount = chorusGroup.SlideIds.Count;
        var verseSlideCount = verseGroup.SlideIds.Count;
        Assert.AreEqual(chorusSlideCount * 2 + verseSlideCount, seq.Count);

        // All instance keys must be unique.
        var keys = seq.Instances.Select(i => i.InstanceKey).ToList();
        Assert.AreAllDistinct(keys, "each repeated position needs a distinct instance key");

        // Two occurrences of the same chorus slide should share SlideId but differ in InstanceKey.
        var chorusSlideId = chorusGroup.SlideIds[0];
        var chorusInstances = seq.Instances.Where(i => i.SlideId == chorusSlideId).ToList();
        Assert.IsGreaterThanOrEqualTo(2, chorusInstances.Count());
        Assert.Contains(0, chorusInstances.Select(i => i.OccurrenceIndex));
        Assert.Contains(1, chorusInstances.Select(i => i.OccurrenceIndex));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static PresentationProject BuildTwoGroupProject(string id) =>
        new()
        {
            Manifest = new PresentationManifest
            {
                PresentationId = id,
                Title = "Test Song",
                CreatedAt = "2026-01-01T00:00:00.000Z",
                UpdatedAt = "2026-01-01T00:00:00.000Z",
                AspectRatio = "16:9",
            },
            Slides =
            [
                new PresentationSlide { Id = "v1", Type = "song", Section = "verse",  SectionLabel = "Verse 1" },
                new PresentationSlide { Id = "v2", Type = "song", Section = "verse",  SectionLabel = "Verse 1" },
                new PresentationSlide { Id = "c1", Type = "song", Section = "chorus", SectionLabel = "Chorus"  },
                new PresentationSlide { Id = "c2", Type = "song", Section = "chorus", SectionLabel = "Chorus"  },
            ],
            Arrangement = new PresentationArrangement { Order = ["v1", "v2", "c1", "c2"] },
        };
}