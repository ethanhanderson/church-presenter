using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class SlideSceneCompilerTests
{
    [TestMethod]
    public void Compile_creates_host_neutral_nodes_for_current_slide_layers()
    {
        PresentationProject project = CreateProject(CreateMixedSlide(10));
        SlideSceneCompiler compiler = new();

        SceneCompileResult result = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
            RuntimeTokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["timer.main"] = "05:00",
            },
        });

        Assert.IsEmpty(result.Diagnostics.Errors);
        Assert.HasCount(10, result.Scene.Nodes);
        Assert.Contains(text => text.Text.Contains("05:00", StringComparison.Ordinal), result.Scene.Nodes.OfType<TextSceneNode>());
        Assert.IsNotEmpty(result.Scene.Nodes.OfType<ShapeSceneNode>());
        Assert.IsTrue((result.Scene.Nodes.OfType<MediaSceneNode>().Any() || result.Scene.Nodes.OfType<RasterImageSceneNode>().Any()));
        Assert.Contains(dependency => dependency.Kind == SceneDependencyKind.Media, result.Scene.Dependencies);
    }

    [TestMethod]
    public void Compile_unset_slide_background_is_transparent_AUTH_019_AC_024()
    {
        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-inherit",
            Layers = [CreateTextLayer("text-1", "Inherit")],
        });
        project.Manifest.Background = new SolidSlideBackground { Color = "#336699" };
        ThemeTemplateSlide themeSlide = new()
        {
            Id = "theme-verse",
            Background = new SolidSlideBackground { Color = "#445566" },
        };
        SlideSceneCompiler compiler = new();

        SlideScene scene = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
            ThemeSlide = themeSlide,
        }).Scene;

        Assert.AreEqual("transparent", scene.Background.Color);
        Assert.AreEqual(RenderAlphaMode.StraightAlpha, scene.Background.AlphaMode);
        Assert.AreEqual<double>(0, scene.Background.Opacity);
    }

    [TestMethod]
    public void Compile_slide_background_fill_paints_and_ignores_manifest_default_AUTH_019_AC_024()
    {
        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-override",
            Background = new SolidSlideBackground { Color = "#112233" },
            Layers = [CreateTextLayer("text-1", "Override")],
        });
        project.Manifest.Background = new SolidSlideBackground { Color = "#336699" };
        SlideSceneCompiler compiler = new();

        SlideScene scene = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene;

        Assert.AreEqual("#112233", scene.Background.Color);
    }

    [TestMethod]
    public void Compile_preserves_transparent_background_as_alpha_scene()
    {
        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-transparent",
            Background = new TransparentSlideBackground(),
            Layers =
            [
                CreateTextLayer("text-1", "Lower third"),
            ],
        });
        SlideSceneCompiler compiler = new();

        SlideScene scene = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene;

        Assert.AreEqual(RenderAlphaMode.StraightAlpha, scene.Background.AlphaMode);
    }

    [TestMethod]
    public void Compile_keeps_fill_stroke_shadow_document_order_index_zero_on_top_REQ_OBJ_010()
    {
        ShapeLayer layer = CreateShapeLayer("shape-stack");
        layer.Fills =
        [
            new LayerFillModel { Id = "fill-top", Kind = "solid", Color = "#FF0000", Enabled = true },
            new LayerFillModel { Id = "fill-under", Kind = "solid", Color = "#00FF00", Enabled = true },
        ];
        layer.Strokes =
        [
            new LayerStrokeModel { Id = "stroke-top", Kind = "solid", Color = "#0000FF", Width = 4, Enabled = true },
            new LayerStrokeModel { Id = "stroke-under", Kind = "solid", Color = "#FFFF00", Width = 2, Enabled = true },
        ];
        layer.Shadows =
        [
            new LayerShadowModel { Id = "shadow-top", Enabled = true, Color = "#111111", Offset = 12 },
            new LayerShadowModel { Id = "shadow-under", Enabled = true, Color = "#222222", Offset = 4 },
        ];

        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-stack",
            Layers = [layer],
        });
        SlideSceneCompiler compiler = new();

        ShapeSceneNode shape = Assert.ContainsSingle(compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene.Nodes.OfType<ShapeSceneNode>());

        Assert.AreSequenceEqual(new string[] { "fill-top", "fill-under" }, shape.Fills.Select(static fill => fill.Id));
        Assert.AreSequenceEqual(new string[] { "stroke-top", "stroke-under" }, shape.Strokes.Select(static stroke => stroke.Id));
        Assert.AreSequenceEqual(new string[] { "#111111", "#222222" }, shape.Shadows.Select(static shadow => shadow.Color));
        Assert.AreEqual("#111111", shape.Shadow.Color);
    }

    [TestMethod]
    public void Compile_binds_theme_text_placeholder_to_slide_raw_text()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-themed",
            Section = "verse",
            TextBlocks = [PresentationModelUtilities.CreateTextBlock("Amazing grace", "verse")],
        };
        PresentationProject project = CreateProject(slide);
        ThemeTemplateSlide themeSlide = new()
        {
            Id = "theme-verse",
            LayoutType = "verse",
            Layers =
            [
                new TextLayer
                {
                    Id = "theme-text",
                    Name = "Lyrics",
                    Content = "Placeholder",
                    TextBinding = new ThemeTextBinding { Role = "verse" },
                    Transform = new LayerTransformModel
                    {
                        X = 100,
                        Y = 100,
                        Width = 1000,
                        Height = 200,
                        Opacity = 1,
                    },
                    Style = PresentationModelUtilities.CreateDefaultTextStyle(),
                },
            ],
        };

        SlideScene scene = new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = slide,
            ThemeSlide = themeSlide,
        }).Scene;

        Assert.ContainsSingle(node =>
            node.Text == "Amazing grace" &&
            node.SourceReference == "themeLayer:theme-text", scene.Nodes.OfType<TextSceneNode>());
    }

    [TestMethod]
    public void Compile_editor_uses_slide_text_layer_when_theme_shares_the_text_block_REQ_SEL_066()
    {
        SlideTextBlock block = PresentationModelUtilities.CreateTextBlock("Amazing grace", "verse");
        var slideText = new TextLayer
        {
            Id = "slide-text",
            Name = "Lyrics",
            Content = "Placeholder on the slide",
            TextBinding = new ThemeTextBinding { Role = "verse", TextBlockId = block.Id },
            Transform = new LayerTransformModel { X = 40, Y = 80, Width = 600, Height = 160, Opacity = 1 },
            Style = PresentationModelUtilities.CreateDefaultTextStyle(),
        };
        PresentationSlide slide = new()
        {
            Id = "slide-themed",
            TextBlocks = [block],
            Layers = [slideText],
        };
        ThemeTemplateSlide themeSlide = new()
        {
            Id = "theme-verse",
            Layers =
            [
                new TextLayer
                {
                    Id = "theme-text",
                    Name = "Lyrics",
                    Content = "Theme placeholder",
                    TextBinding = new ThemeTextBinding { Role = "verse", TextBlockId = block.Id },
                    Transform = new LayerTransformModel { X = 100, Y = 100, Width = 1000, Height = 200, Opacity = 1 },
                    Style = PresentationModelUtilities.CreateDefaultTextStyle(),
                },
            ],
        };

        SlideScene editorScene = new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            ThemeSlide = themeSlide,
            Intent = RenderIntent.Editor,
        }).Scene;

        Assert.ContainsSingle(node =>
            node.Id == "slide-text"
            && node.Text == "Amazing grace"
            && node.SourceReference == "slideLayer:slide-text", editorScene.Nodes.OfType<TextSceneNode>());
        Assert.DoesNotContain(node => node.Id == "theme-text", editorScene.Nodes);

        SlideScene previewScene = new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            ThemeSlide = themeSlide,
            Intent = RenderIntent.Preview,
        }).Scene;

        Assert.ContainsSingle(node =>
            node.Id == "theme-text" && node.Text == "Amazing grace", previewScene.Nodes.OfType<TextSceneNode>());
        Assert.DoesNotContain(node => node.Id == "slide-text", previewScene.Nodes);
    }

    [TestMethod]
    public void Compile_attaches_presentation_dependency_stamp_and_failure()
    {
        PresentationProject project = CreateProject(CreateMixedSlide(1));
        SlideSceneCompiler compiler = new();
        ContentAccessFailure failure = new()
        {
            Kind = ContentAccessFailureKind.Outdated,
            Path = project.SourcePath,
            Message = "Presentation changed after cue preparation.",
        };
        ContentResourceStamp stamp = new()
        {
            Path = project.SourcePath,
            Exists = true,
            Failure = failure,
        };

        SlideScene scene = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
            DependencyStamps = new Dictionary<string, ContentResourceStamp>(StringComparer.OrdinalIgnoreCase)
            {
                [project.SourcePath] = stamp,
            },
        }).Scene;

        Assert.ContainsSingle(dependency =>
            dependency.Kind == SceneDependencyKind.Presentation &&
            dependency.Stamp == stamp &&
            dependency.FailureKind == ContentAccessFailureKind.Outdated, scene.Dependencies);
    }

    [TestMethod]
    public void Compile_disabled_text_fill_stays_on_the_node_and_does_not_paint_REQ_OBJ_021()
    {
        TextLayer layer = CreateTextLayer("text-fill", "New text");
        layer.Style!.Color = "#FF7F39";
        layer.Fills =
        [
            new LayerFillModel
            {
                Id = "fill-1",
                Kind = "solid",
                Color = "#FF7F39",
                Opacity = 1,
                Enabled = false,
            },
        ];
        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-text-fill",
            Layers = [layer],
        });

        TextSceneNode text = Assert.ContainsSingle(new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene.Nodes.OfType<TextSceneNode>());

        Assert.ContainsSingle(text.Fills);
        Assert.IsFalse(text.Fills[0].Enabled);
        Assert.AreEqual("#FF7F39", text.Fills[0].Color);
        Assert.AreEqual("#FF7F39", text.Color);
        Assert.IsFalse(TextGlyphFillPolicy.DrawsGlyphFill(text.Fills));
        Assert.IsFalse(TextGlyphFillPolicy.DrawsStrikethrough(text.Fills));
        Assert.IsFalse(TextGlyphFillPolicy.DrawsUnderline(text.Fills, hasOwnFill: false));
        Assert.IsTrue(TextGlyphFillPolicy.DrawsUnderline(text.Fills, hasOwnFill: true));
    }

    [TestMethod]
    public void Compile_object_effect_stack_AC_OBJ_016()
    {
        ShapeLayer layered = CreateShapeLayer("shape-effects");
        layered.Effects =
        [
            new GlassEffectModel { Id = "glass", Enabled = true, Refraction = 80 },
            new DropShadowEffectModel
            {
                Id = "drop",
                Enabled = true,
                OffsetX = 0,
                OffsetY = 4,
                Blur = 4,
                Spread = 2,
            },
            new LayerBlurEffectModel
            {
                Id = "blur",
                Enabled = true,
                BlurType = "progressive",
                Radius = 8,
                StartRadius = 1,
            },
        ];

        ShapeSceneNode compiled = CompileShape(layered);
        Assert.AreSequenceEqual(new SceneEffectKind[] { SceneEffectKind.Glass, SceneEffectKind.DropShadow, SceneEffectKind.LayerBlur }, compiled.Effects.Select(static effect => effect.Kind));
        Assert.AreEqual<double>(0, compiled.Effects[1].OffsetX);
        Assert.AreEqual<double>(4, compiled.Effects[1].OffsetY);
        Assert.AreEqual<double>(4, compiled.Effects[1].Blur);
        Assert.AreEqual<double>(2, compiled.Effects[1].Spread);
        Assert.AreEqual(SceneBlurStyle.Progressive, compiled.Effects[2].BlurStyle);
        Assert.AreEqual<double>(1, compiled.Effects[2].StartBlur);
        Assert.AreEqual<double>(8, compiled.Effects[2].EndBlur);

        ShapeLayer legacy = CreateShapeLayer("shape-legacy");
        legacy.Effects = [];
        legacy.Shadows =
        [
            new LayerShadowModel
            {
                Id = "legacy",
                Enabled = true,
                Angle = 0,
                Offset = 10,
                Radius = 3,
                Color = "#000000",
                Opacity = 0.5,
            },
        ];

        ShapeSceneNode migrated = CompileShape(legacy);
        SceneLayerEffect drop = Assert.ContainsSingle(migrated.Effects);
        Assert.AreEqual(SceneEffectKind.DropShadow, drop.Kind);
        Assert.AreEqual(10, drop.OffsetX, 1e-6);
        Assert.AreEqual(0, drop.OffsetY, 1e-6);
        Assert.AreEqual<double>(3, drop.Blur);
    }

    private static ShapeSceneNode CompileShape(ShapeLayer layer)
    {
        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-effects",
            Layers = [layer],
        });

        return Assert.ContainsSingle(new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene.Nodes.OfType<ShapeSceneNode>());
    }

    private static PresentationProject CreateProject(PresentationSlide slide)
    {
        return new PresentationProject
        {
            SourcePath = "C:/content/Presentations/test.cpres",
            Manifest = new PresentationManifest
            {
                PresentationId = "presentation-1",
                Title = "Test Presentation",
                UpdatedAt = "2026-05-04T00:00:00Z",
                SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 },
            },
            Slides = [slide],
        };
    }

    private static PresentationSlide CreateMixedSlide(int layerCount)
    {
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            UpdatedAt = "2026-05-04T00:00:00Z",
            Background = new SolidSlideBackground { Color = "#000000" },
        };

        for (int index = 0; index < layerCount; index++)
        {
            slide.Layers.Add((index % 3) switch
            {
                0 => CreateTextLayer($"text-{index}", $"Layer {index} {{{{timer.main}}}}"),
                1 => CreateShapeLayer($"shape-{index}"),
                _ => CreateMediaLayer($"media-{index}"),
            });
        }

        return slide;
    }

    private static TextLayer CreateTextLayer(string id, string text)
    {
        return new TextLayer
        {
            Id = id,
            Name = "Text",
            Content = text,
            Transform = new LayerTransformModel
            {
                X = 100,
                Y = 100,
                Width = 800,
                Height = 120,
                Opacity = 1,
            },
            Style = new TextStyleModel
            {
                Font = new TextFontModel { Family = "Segoe UI", Size = 72, Weight = 700 },
                Color = "#FFFFFF",
            },
        };
    }

    private static ShapeLayer CreateShapeLayer(string id)
    {
        return new ShapeLayer
        {
            Id = id,
            Name = "Shape",
            ShapeType = "rectangle",
            Transform = new LayerTransformModel
            {
                X = 120,
                Y = 240,
                Width = 640,
                Height = 160,
                Opacity = 0.9,
            },
            Style = new ShapeStyleModel
            {
                Fill = "#1D4ED8",
                Stroke = "#FFFFFF",
                StrokeWidth = 2,
            },
        };
    }

    private static MediaLayer CreateMediaLayer(string id)
    {
        return new MediaLayer
        {
            Id = id,
            Name = "Media",
            MediaId = $"asset-{id}",
            MediaType = "image",
            Fit = "cover",
            Transform = new LayerTransformModel
            {
                X = 240,
                Y = 360,
                Width = 640,
                Height = 360,
                Opacity = 1,
            },
        };
    }
}
