using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Shared fixture slides for rendering tests (rendering and slide-object specs, fixture list):
/// lyric only; shape with gradient; video fill; timer binding; theme and slide text binding; group with two children.
/// </summary>
internal static class RenderingFixtures
{
    public static readonly SlideSceneCompiler Compiler = new();

    public static PresentationProject Project(PresentationSlide slide) => new()
    {
        SourcePath = "C:/content/Presentations/fixture.cpres",
        Manifest = new PresentationManifest
        {
            PresentationId = "presentation-fixture",
            SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 },
        },
        Slides = [slide],
    };

    public static LayerTransformModel Box(double x = 100, double y = 100, double width = 400, double height = 200) => new()
    {
        X = x,
        Y = y,
        Width = width,
        Height = height,
        Opacity = 1,
    };

    public static SceneCompileResult Compile(PresentationSlide slide, RenderIntent intent = RenderIntent.Editor) =>
        Compiler.Compile(new SceneCompileRequest
        {
            Project = Project(slide),
            Slide = slide,
            Intent = intent,
        });

    public static TextLayer Text(string id, string content, LayerTransformModel? box = null) => new()
    {
        Id = id,
        Content = content,
        Transform = box ?? Box(),
        Style = PresentationModelUtilities.CreateDefaultTextStyle(),
    };

    public static PresentationSlide LyricOnly() => new()
    {
        Id = "fixture-lyric",
        Layers = [Text("lyric", "Amazing grace, how sweet the sound")],
    };

    public static PresentationSlide ShapeWithGradient() => new()
    {
        Id = "fixture-gradient",
        Layers =
        [
            new ShapeLayer
            {
                Id = "gradient-shape",
                ShapeType = "rectangle",
                Transform = Box(),
                Fills =
                [
                    new LayerFillModel
                    {
                        Id = "gradient-fill",
                        Kind = "linearGradient",
                        Enabled = true,
                        Gradient = new FillGradientModel
                        {
                            Angle = 90,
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

    public static PresentationSlide VideoFill() => new()
    {
        Id = "fixture-video-fill",
        Layers =
        [
            new ShapeLayer
            {
                Id = "video-shape",
                ShapeType = "ellipse",
                Transform = Box(),
                Fills = [new LayerFillModel { Id = "video-fill", Kind = "video", MediaId = "asset-video", Enabled = true }],
            },
        ],
    };

    public static PresentationSlide TimerBinding() => new()
    {
        Id = "fixture-timer",
        Layers =
        [
            Text("lyric-top", "Verse one"),
            new TextLayer
            {
                Id = "timer",
                RuntimeTextBinding = new RuntimeTextBinding { ProviderId = "timer.main", Kind = "countdown", Format = "m:ss" },
                Transform = Box(100, 400),
                Style = PresentationModelUtilities.CreateDefaultTextStyle(),
            },
            Text("lyric-bottom", "Verse two", Box(100, 700)),
        ],
    };

    public static PresentationSlide ThemeAndSlideTextBinding() => new()
    {
        Id = "fixture-theme-binding",
        TextBlocks = [PresentationModelUtilities.CreateTextBlock("Theme title", "title")],
        Layers =
        [
            new TextLayer
            {
                Id = "theme-feed",
                TextBinding = new ThemeTextBinding { Role = "title" },
                Content = "placeholder",
                Transform = Box(),
                Style = PresentationModelUtilities.CreateDefaultTextStyle(),
            },
        ],
    };

    /// <summary>A group that owns two shapes; the children are listed only through <c>childIds</c>.</summary>
    public static PresentationSlide GroupWithTwoChildren(bool childrenAlsoTopLevel = false)
    {
        ShapeLayer left = new() { Id = "child-left", ShapeType = "rectangle", Transform = Box(200, 200, 100, 100) };
        ShapeLayer right = new() { Id = "child-right", ShapeType = "ellipse", Transform = Box(400, 200, 100, 100) };
        GroupLayer group = new() { Id = "group", Transform = Box(200, 200, 300, 100), ChildIds = ["child-left", "child-right"] };
        return new PresentationSlide
        {
            Id = "fixture-group",
            Layers = childrenAlsoTopLevel ? [left, right, group] : [group, left, right],
        };
    }
}
