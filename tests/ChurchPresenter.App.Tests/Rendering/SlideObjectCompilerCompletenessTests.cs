using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Documents;

using FluentAssertions;

using System.Text.Json;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class SlideObjectCompilerCompletenessTests
{
    private static readonly SlideSceneCompiler Compiler = new();

    [Fact]
    public void Compile_theme_binding_emits_static_text_node()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-theme",
            TextBlocks = [PresentationModelUtilities.CreateTextBlock("Hello theme", "title")],
            Layers =
            [
                new TextLayer
                {
                    Id = "theme-feed",
                    TextBinding = new ThemeTextBinding { Role = "title" },
                    Content = "placeholder",
                    Transform = DefaultTransform(),
                    Style = PresentationModelUtilities.CreateDefaultTextStyle(),
                },
            ],
        };

        SlideScene scene = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene;

        scene.Nodes.OfType<TextSceneNode>().Should().ContainSingle();
        scene.Nodes.OfType<TextSceneNode>().Single().Text.Should().Be("Hello theme");
        scene.Nodes.OfType<TextSceneNode>().Single().PaintClass.Should().Be(ScenePaintClass.StaticVector);
        scene.Nodes.Should().NotContain(node => node is DynamicTextSceneNode);
    }

    [Fact]
    public void Compile_runtime_text_binding_emits_dynamic_text_node()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-runtime",
            Layers =
            [
                new TextLayer
                {
                    Id = "clock",
                    RuntimeTextBinding = new RuntimeTextBinding
                    {
                        ProviderId = "timer.main",
                        Kind = "countdown",
                        Format = "m:ss",
                    },
                    Transform = DefaultTransform(),
                    Style = PresentationModelUtilities.CreateDefaultTextStyle(),
                },
            ],
        };

        SlideScene scene = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene;

        DynamicTextSceneNode dynamic = scene.Nodes.OfType<DynamicTextSceneNode>().Should().ContainSingle().Subject;
        dynamic.PaintClass.Should().Be(ScenePaintClass.DynamicGlyphs);
        dynamic.Binding.ProviderId.Should().Be("timer.main");
    }

    [Fact]
    public void Compile_output_visibility_omits_on_audience_but_keeps_on_editor()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-visibility",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "denied-shape",
                    OutputVisibility = new OutputVisibilityModel
                    {
                        DenyScreens = ["stream"],
                    },
                    Transform = DefaultTransform(),
                },
            ],
        };

        SceneCompileRequest baseRequest = new()
        {
            Project = CreateProject(slide),
            Slide = slide,
            DestinationScreenClass = "stream",
        };

        SlideScene audience = Compiler.Compile(baseRequest with { Intent = RenderIntent.AudienceOutput }).Scene;
        SlideScene editor = Compiler.Compile(baseRequest with { Intent = RenderIntent.Editor }).Scene;

        audience.Nodes.Should().BeEmpty();
        editor.Nodes.Should().ContainSingle(node => node.Id == "denied-shape");
    }

    [Fact]
    public void Compile_editor_hidden_still_included_on_audience_output()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-editor-hidden",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "ghost-shape",
                    EditorHidden = true,
                    Transform = DefaultTransform(),
                },
            ],
        };

        SlideScene scene = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            Intent = RenderIntent.AudienceOutput,
        }).Scene;

        scene.Nodes.Should().ContainSingle(node => node.Id == "ghost-shape" && node.EditorHidden);
    }

    [Fact]
    public void Compile_shape_family_params_round_trip()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-shape",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "star",
                    ShapeType = "star",
                    Roundness = 0.25,
                    PointCount = 7,
                    InnerRadius = 0.4,
                    SideCount = 8,
                    ArrowControl = new ArrowControlModel { StartStyle = "none", EndStyle = "triangle" },
                    Transform = new LayerTransformModel
                    {
                        X = 10,
                        Y = 20,
                        Width = 300,
                        Height = 200,
                        CornerRadius = 12,
                        CornerRadiusTopLeft = 4,
                        CornerRadiusTopRight = 6,
                        CornerRadiusBottomRight = 8,
                        CornerRadiusBottomLeft = 10,
                    },
                },
            ],
        };

        ShapeSceneNode shape = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Should().ContainSingle().Subject;

        shape.Roundness.Should().Be(0.25);
        shape.PointCount.Should().Be(7);
        shape.InnerRadius.Should().Be(0.4);
        shape.SideCount.Should().Be(8);
        shape.ArrowControl!.EndStyle.Should().Be("triangle");
        shape.Transform.CornerRadiusTopLeft.Should().Be(4);
        shape.Transform.CornerRadiusBottomLeft.Should().Be(10);
    }

    [Fact]
    public void Compile_prefers_build_steps_over_animations_build_in()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-build",
            Layers =
            [
                new ShapeLayer { Id = "always", Visible = true, Transform = DefaultTransform() },
                new ShapeLayer { Id = "step-two", Visible = true, Transform = DefaultTransform() },
            ],
            BuildSteps =
            [
                new SlideBuildStep { Id = "s1", LayerId = "always", Direction = "in" },
                new SlideBuildStep { Id = "s2", LayerId = "step-two", Direction = "in" },
            ],
            Animations = new SlideAnimations
            {
                BuildIn =
                [
                    new BuildStep { Id = "legacy", LayerId = "step-two" },
                ],
            },
        };

        SlideScene scene = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            BuildIndex = 0,
        }).Scene;

        scene.Nodes.Should().HaveCount(2);
        scene.Nodes.Single(node => node.Id == "always").IsVisible.Should().BeTrue();
        scene.Nodes.Single(node => node.Id == "step-two").IsVisible.Should().BeFalse();
    }

    [Fact]
    public void Compile_build_out_hides_layer_once_step_is_reached()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-build-out",
            Layers =
            [
                new ShapeLayer { Id = "title", Visible = true, Transform = DefaultTransform() },
                new ShapeLayer { Id = "body", Visible = true, Transform = DefaultTransform() },
            ],
            BuildSteps =
            [
                new SlideBuildStep { Id = "in-body", LayerId = "body", Direction = "in" },
                new SlideBuildStep { Id = "out-title", LayerId = "title", Direction = "out" },
            ],
        };

        SlideScene atFirst = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            BuildIndex = 0,
        }).Scene;

        atFirst.Nodes.Single(node => node.Id == "body").IsVisible.Should().BeTrue();
        atFirst.Nodes.Single(node => node.Id == "title").IsVisible.Should().BeTrue();

        SlideScene afterOut = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            BuildIndex = 1,
        }).Scene;

        afterOut.Nodes.Single(node => node.Id == "body").IsVisible.Should().BeTrue();
        afterOut.Nodes.Single(node => node.Id == "title").IsVisible.Should().BeFalse();
    }

    [Fact]
    public void Compile_later_unreached_build_in_does_not_hide_a_revealed_layer()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-repeat-in",
            Layers =
            [
                new ShapeLayer { Id = "title", Visible = true, Transform = DefaultTransform() },
            ],
            BuildSteps =
            [
                new SlideBuildStep { Id = "in-1", LayerId = "title", Direction = "in" },
                new SlideBuildStep { Id = "in-2", LayerId = "title", Direction = "in" },
                new SlideBuildStep { Id = "in-3", LayerId = "title", Direction = "in" },
            ],
        };

        SlideScene scene = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            BuildIndex = 0,
        }).Scene;

        scene.Nodes.Should().ContainSingle().Which.IsVisible.Should().BeTrue();
    }

    [Fact]
    public void Compile_negative_build_index_shows_every_visible_layer()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-editor-builds",
            Layers =
            [
                new ShapeLayer { Id = "now", Visible = true, Transform = DefaultTransform() },
                new ShapeLayer { Id = "later", Visible = true, Transform = DefaultTransform() },
            ],
            BuildSteps =
            [
                new SlideBuildStep { Id = "in-now", LayerId = "now", Direction = "in" },
                new SlideBuildStep { Id = "in-later", LayerId = "later", Direction = "in" },
            ],
        };

        SlideScene scene = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            BuildIndex = -1,
        }).Scene;

        scene.Nodes.Should().HaveCount(2);
        scene.Nodes.Should().OnlyContain(node => node.IsVisible);
    }

    [Fact]
    public void Compile_object_ref_inherits_live_surface_from_video_target()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-object-ref",
            Layers =
            [
                new MediaLayer
                {
                    Id = "video-source",
                    MediaId = "asset-video",
                    MediaType = "video",
                    Transform = DefaultTransform(),
                },
                new ShapeLayer
                {
                    Id = "mirror",
                    Transform = DefaultTransform(),
                    Fills =
                    [
                        new LayerFillModel
                        {
                            Id = "ref-fill",
                            Kind = "objectRef",
                            ObjectId = "video-source",
                            Enabled = true,
                        },
                    ],
                },
            ],
        };

        ShapeSceneNode mirror = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            DependencyStamps = new Dictionary<string, ContentResourceStamp>(StringComparer.OrdinalIgnoreCase)
            {
                ["asset-video"] = new ContentResourceStamp { Path = "asset-video", Exists = true },
            },
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single(node => node.Id == "mirror");

        mirror.PaintClass.Should().Be(ScenePaintClass.LiveSurface);
    }

    [Fact]
    public void Compile_missing_media_emits_placeholder_and_unresolved_dependency()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-missing-media",
            Layers =
            [
                new MediaLayer
                {
                    Id = "missing-image",
                    MediaId = "missing-asset",
                    MediaType = "image",
                    Transform = DefaultTransform(),
                },
            ],
        };

        SceneCompileResult result = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
            DependencyStamps = new Dictionary<string, ContentResourceStamp>(StringComparer.OrdinalIgnoreCase)
            {
                ["missing-asset"] = new ContentResourceStamp
                {
                    Path = "missing-asset",
                    Exists = false,
                },
            },
        });

        result.Scene.Nodes.Should().ContainSingle(node => node.IsPlaceholder);
        result.Diagnostics.Warnings.Should().Contain(message => message.Contains("missing", StringComparison.OrdinalIgnoreCase));
        result.Scene.Dependencies.Should().Contain(dependency =>
            dependency.Kind == SceneDependencyKind.Media
            && dependency.Id == "missing-asset"
            && dependency.IsResolved == false);
    }

    [Fact]
    public void Compile_stroke_dash_and_position_survive()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-stroke",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "stroked",
                    Transform = DefaultTransform(),
                    Strokes =
                    [
                        new LayerStrokeModel
                        {
                            Id = "stroke-1",
                            Color = "#FFFFFF",
                            Width = 4,
                            Style = "longDash",
                            Position = "inside",
                            DashPattern = [6, 3],
                        },
                    ],
                },
            ],
        };

        SceneStroke stroke = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single().Strokes.Should().ContainSingle().Subject;

        stroke.Position.Should().Be("inside");
        stroke.DashPattern.Should().Equal(6, 3);
    }

    [Fact]
    public void Compile_stroke_join_miter_and_width_profile_survive()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-stroke-join",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "stroked",
                    Transform = DefaultTransform(),
                    Strokes =
                    [
                        new LayerStrokeModel
                        {
                            Id = "stroke-1",
                            Color = "#FFFFFF",
                            Width = 4,
                            Join = "miter",
                            MiterAngle = 28.96,
                            WidthProfile = "wedge",
                            WidthProfileReversed = true,
                        },
                    ],
                },
            ],
        };

        SceneStroke stroke = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single().Strokes.Should().ContainSingle().Subject;

        stroke.Join.Should().Be("miter");
        stroke.MiterAngle.Should().BeApproximately(28.96, 0.001);
        stroke.WidthProfile.Should().Be("wedge");
        stroke.WidthProfileReversed.Should().BeTrue();
    }

    [Fact]
    public void Compile_missing_stroke_join_and_profile_use_legacy_defaults()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-stroke-defaults",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "stroked",
                    Transform = DefaultTransform(),
                    Strokes =
                    [
                        new LayerStrokeModel
                        {
                            Id = "stroke-1",
                            Color = "#FFFFFF",
                            Width = 2,
                        },
                    ],
                },
            ],
        };

        SceneStroke stroke = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single().Strokes.Should().ContainSingle().Subject;

        stroke.Join.Should().Be("round");
        stroke.WidthProfile.Should().Be("uniform");
        stroke.MiterAngle.Should().BeApproximately(28.96, 0.001);
        stroke.WidthProfileReversed.Should().BeFalse();
    }

    [Fact]
    public void Compile_gradient_stroke_survives()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-gradient-stroke",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "stroked",
                    Transform = DefaultTransform(),
                    Strokes =
                    [
                        new LayerStrokeModel
                        {
                            Id = "stroke-1",
                            Kind = "linearGradient",
                            Color = "#FFFFFF",
                            Width = 4,
                            Gradient = new FillGradientModel
                            {
                                Angle = 45,
                                Stops =
                                [
                                    new GradientStop { Color = "#FF0000", Position = 0 },
                                    new GradientStop { Color = "#0000FF", Position = 100 },
                                ],
                            },
                        },
                    ],
                },
            ],
        };

        SceneStroke stroke = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single().Strokes.Should().ContainSingle().Subject;

        stroke.Kind.Should().Be(ObjectFillKind.LinearGradient);
        stroke.Gradient.Should().NotBeNull();
        stroke.Gradient!.Angle.Should().Be(45);
        stroke.Gradient.Stops.Should().HaveCount(2);
        stroke.Gradient.Stops[0].Color.Should().Be("#FF0000");
        stroke.Gradient.Stops[1].Color.Should().Be("#0000FF");
    }

    [Fact]
    public void Compile_diamond_gradient_fill_and_stroke_survives()
    {
        FillGradientModel gradient = new()
        {
            Angle = 30,
            Stops =
            [
                new GradientStop { Color = "#112233", Position = 0 },
                new GradientStop { Color = "#445566", Position = 100 },
            ],
        };

        PresentationSlide slide = new()
        {
            Id = "slide-diamond-gradient",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "diamond",
                    Transform = DefaultTransform(),
                    Fills =
                    [
                        new LayerFillModel
                        {
                            Id = "fill-1",
                            Kind = "diamondGradient",
                            Color = "#FFFFFF",
                            Gradient = gradient,
                        },
                    ],
                    Strokes =
                    [
                        new LayerStrokeModel
                        {
                            Id = "stroke-1",
                            Kind = "diamondGradient",
                            Color = "#FFFFFF",
                            Width = 3,
                            Gradient = gradient,
                        },
                    ],
                },
            ],
        };

        ShapeSceneNode node = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single();

        SceneFill fill = node.Fills.Should().ContainSingle().Subject;
        fill.Kind.Should().Be(ObjectFillKind.DiamondGradient);
        fill.Gradient.Should().NotBeNull();
        fill.Gradient!.Angle.Should().Be(30);
        fill.Gradient.Stops.Should().HaveCount(2);

        SceneStroke stroke = node.Strokes.Should().ContainSingle().Subject;
        stroke.Kind.Should().Be(ObjectFillKind.DiamondGradient);
        stroke.Gradient.Should().NotBeNull();
        stroke.Gradient!.Stops[0].Color.Should().Be("#112233");
    }

    [Fact]
    public void Compile_gradient_stop_opacity_survives()
    {
        FillGradientModel gradient = new()
        {
            Angle = 90,
            Stops =
            [
                new GradientStop { Color = "#FFFFFF", Position = 0, Opacity = 1 },
                new GradientStop { Color = "#FFFFFF", Position = 100, Opacity = 0.36 },
            ],
        };

        PresentationSlide slide = new()
        {
            Id = "slide-stop-opacity",
            Layers =
            [
                new ShapeLayer
                {
                    Id = "shape",
                    Transform = DefaultTransform(),
                    Fills =
                    [
                        new LayerFillModel
                        {
                            Id = "fill-1",
                            Kind = "linearGradient",
                            Color = "#FFFFFF",
                            Gradient = gradient,
                        },
                    ],
                },
            ],
        };

        ShapeSceneNode node = Compiler.Compile(new SceneCompileRequest
        {
            Project = CreateProject(slide),
            Slide = slide,
        }).Scene.Nodes.OfType<ShapeSceneNode>().Single();

        SceneFill fill = node.Fills.Should().ContainSingle().Subject;
        fill.Gradient.Should().NotBeNull();
        fill.Gradient!.Stops[1].Opacity.Should().Be(0.36);
    }

    [Fact]
    public void Json_read_migrates_legacy_runtime_text_binding_shape()
    {
        const string json = """
            {
              "type": "text",
              "id": "legacy-clock",
              "textBinding": {
                "providerId": "clock.system",
                "kind": "clock"
              }
            }
            """;

        JsonSerializerOptions options = PresentationJsonSerialization.CreateOptions();
        TextLayer layer = JsonSerializer.Deserialize<TextLayer>(json, options)!;

        layer.RuntimeTextBinding.Should().NotBeNull();
        layer.RuntimeTextBinding!.ProviderId.Should().Be("clock.system");
        layer.TextBinding.Should().BeNull();

        string written = JsonSerializer.Serialize(layer, options);
        written.Should().Contain("\"textBinding\"");
        written.Should().NotContain("runtimeTextBinding");
    }

    [Fact]
    public void Json_write_keeps_slide_transition_when_build_steps_exist()
    {
        PresentationSlide slide = new()
        {
            Id = "slide-transition",
            BuildSteps = [new SlideBuildStep { LayerId = "layer-a" }],
            Animations = new SlideAnimations
            {
                Transition = new SlideTransition { Type = "dissolve", Duration = 400 },
                BuildIn = [new BuildStep { LayerId = "legacy" }],
            },
        };

        JsonSerializerOptions options = PresentationJsonSerialization.CreateOptions();
        string json = JsonSerializer.Serialize(slide, options);

        json.Should().Contain("\"buildSteps\"");
        json.Should().Contain("dissolve");
        json.Should().NotContain("\"buildIn\"");

        PresentationSlide roundTrip = JsonSerializer.Deserialize<PresentationSlide>(json, options)!;
        roundTrip.Animations.Should().NotBeNull();
        roundTrip.Animations!.Transition!.Type.Should().Be("dissolve");
        roundTrip.Animations.Transition.Duration.Should().Be(400);
        roundTrip.BuildSteps.Should().ContainSingle(step => step.LayerId == "layer-a");
    }

    private static PresentationProject CreateProject(PresentationSlide slide) => new()
    {
        SourcePath = "C:/content/Presentations/test.cpres",
        Manifest = new PresentationManifest
        {
            PresentationId = "presentation-1",
            SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 },
        },
        Slides = [slide],
    };

    private static LayerTransformModel DefaultTransform() => new()
    {
        X = 100,
        Y = 100,
        Width = 400,
        Height = 200,
        Opacity = 1,
    };
}
