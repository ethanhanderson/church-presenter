using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class SlideSceneCompilerTests
{
    [Fact]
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

        result.Diagnostics.Errors.Should().BeEmpty();
        result.Scene.Nodes.Should().HaveCount(10);
        result.Scene.Nodes.OfType<TextSceneNode>().Should().Contain(text => text.Text.Contains("05:00", StringComparison.Ordinal));
        result.Scene.Nodes.OfType<ShapeSceneNode>().Should().NotBeEmpty();
        (result.Scene.Nodes.OfType<MediaSceneNode>().Any() || result.Scene.Nodes.OfType<RasterImageSceneNode>().Any())
            .Should().BeTrue();
        result.Scene.Dependencies.Should().Contain(dependency => dependency.Kind == SceneDependencyKind.Media);
    }

    [Fact]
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

        scene.Background.Color.Should().Be("transparent");
        scene.Background.AlphaMode.Should().Be(RenderAlphaMode.StraightAlpha);
        scene.Background.Opacity.Should().Be(0);
    }

    [Fact]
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

        scene.Background.Color.Should().Be("#112233");
    }

    [Fact]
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

        scene.Background.AlphaMode.Should().Be(RenderAlphaMode.StraightAlpha);
    }

    [Fact]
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

        ShapeSceneNode shape = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene.Nodes.OfType<ShapeSceneNode>().Should().ContainSingle().Subject;

        shape.Fills.Select(static fill => fill.Id).Should().Equal("fill-top", "fill-under");
        shape.Strokes.Select(static stroke => stroke.Id).Should().Equal("stroke-top", "stroke-under");
        shape.Shadows.Select(static shadow => shadow.Color).Should().Equal("#111111", "#222222");
        shape.Shadow.Color.Should().Be("#111111");
    }

    [Fact]
    public void Compile_is_deterministic_for_unchanged_content()
    {
        PresentationProject project = CreateProject(CreateMixedSlide(25));
        SlideSceneCompiler compiler = new();
        SceneCompileRequest request = new()
        {
            Project = project,
            Slide = project.Slides[0],
        };

        SlideScene first = compiler.Compile(request).Scene;
        SlideScene second = compiler.Compile(request).Scene;

        second.Id.Should().Be(first.Id);
        second.Version.Should().Be(first.Version);
    }

    [Fact]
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

        scene.Nodes.OfType<TextSceneNode>().Should().ContainSingle(node =>
            node.Text == "Amazing grace" &&
            node.SourceReference == "themeLayer:theme-text");
    }

    [Fact]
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

        editorScene.Nodes.OfType<TextSceneNode>().Should().ContainSingle(node =>
            node.Id == "slide-text"
            && node.Text == "Amazing grace"
            && node.SourceReference == "slideLayer:slide-text");
        editorScene.Nodes.Should().NotContain(node => node.Id == "theme-text");

        SlideScene previewScene = new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            ThemeSlide = themeSlide,
            Intent = RenderIntent.Preview,
        }).Scene;

        previewScene.Nodes.OfType<TextSceneNode>().Should().ContainSingle(node =>
            node.Id == "theme-text" && node.Text == "Amazing grace");
        previewScene.Nodes.Should().NotContain(node => node.Id == "slide-text");
    }

    [Fact]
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

        scene.Dependencies.Should().ContainSingle(dependency =>
            dependency.Kind == SceneDependencyKind.Presentation &&
            dependency.Stamp == stamp &&
            dependency.FailureKind == ContentAccessFailureKind.Outdated);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(500)]
    public void Compile_records_performance_metrics_for_high_layer_counts(int layerCount)
    {
        PresentationProject project = CreateProject(CreateMixedSlide(layerCount));
        SlideSceneCompiler compiler = new();

        SceneCompileResult result = compiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
            Intent = RenderIntent.Benchmark,
        });

        result.Scene.Nodes.Should().HaveCount(layerCount);
        result.Diagnostics.NodeCount.Should().Be(layerCount);
        result.Diagnostics.Performance.NodeCount.Should().Be(layerCount);
        result.Diagnostics.CompileDuration.Should().BeGreaterOrEqualTo(TimeSpan.Zero);
    }

    [Fact]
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

        TextSceneNode text = new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene.Nodes.OfType<TextSceneNode>().Should().ContainSingle().Subject;

        text.Fills.Should().ContainSingle();
        text.Fills[0].Enabled.Should().BeFalse();
        text.Fills[0].Color.Should().Be("#FF7F39");
        text.Color.Should().Be("#FF7F39");
        TextGlyphFillPolicy.DrawsGlyphFill(text.Fills).Should().BeFalse();
        TextGlyphFillPolicy.DrawsStrikethrough(text.Fills).Should().BeFalse();
        TextGlyphFillPolicy.DrawsUnderline(text.Fills, hasOwnFill: false).Should().BeFalse();
        TextGlyphFillPolicy.DrawsUnderline(text.Fills, hasOwnFill: true).Should().BeTrue();
    }

    [Fact]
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
        compiled.Effects.Select(static effect => effect.Kind).Should().Equal(
            SceneEffectKind.Glass,
            SceneEffectKind.DropShadow,
            SceneEffectKind.LayerBlur);
        compiled.Effects[1].OffsetX.Should().Be(0);
        compiled.Effects[1].OffsetY.Should().Be(4);
        compiled.Effects[1].Blur.Should().Be(4);
        compiled.Effects[1].Spread.Should().Be(2);
        compiled.Effects[2].BlurStyle.Should().Be(SceneBlurStyle.Progressive);
        compiled.Effects[2].StartBlur.Should().Be(1);
        compiled.Effects[2].EndBlur.Should().Be(8);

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
        SceneLayerEffect drop = migrated.Effects.Should().ContainSingle().Subject;
        drop.Kind.Should().Be(SceneEffectKind.DropShadow);
        drop.OffsetX.Should().BeApproximately(10, 1e-6);
        drop.OffsetY.Should().BeApproximately(0, 1e-6);
        drop.Blur.Should().Be(3);
    }

    private static ShapeSceneNode CompileShape(ShapeLayer layer)
    {
        PresentationProject project = CreateProject(new PresentationSlide
        {
            Id = "slide-effects",
            Layers = [layer],
        });

        return new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = project.Slides[0],
        }).Scene.Nodes.OfType<ShapeSceneNode>().Should().ContainSingle().Subject;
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
