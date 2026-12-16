using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Rendering.Benchmarks.Harness;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>
/// Headless CPU for inspector ColorPicker live preview (REQ-VER-034, REQ-VER-037, REQ-SEL-042).
/// Four ColorChanged samples coalesce to one Editor compile + paint-run plan per display frame.
/// Budget: fill preview &lt; 1 ms per coalesced frame (C671 REQ-VER-037). A report, not a CI gate.
/// </summary>
public class InteractivePaintPreviewBenchmarks
{
    private const int SamplesPerFrame = 4;
    private const int FramesPerInvoke = 60;
    private const double CoalescedFrameBudgetMicroseconds = 1000;

    private readonly SlideSceneCompiler _compiler = new();
    private PresentationProject _project = new();
    private ShapeLayer _shape = null!;
    private int _tick;

    /// <summary>
    /// Makes the coalesced fill preview scenario.
    /// Ensures: the scenario reports time per frame (60 frames per invocation) against the 1 ms budget.
    /// </summary>
    public static IEnumerable<BenchmarkScenario> CreateScenarios()
    {
        InteractivePaintPreviewBenchmarks bench = new();
        yield return BenchmarkScenario.Create(
            nameof(InteractivePaintPreviewBenchmarks),
            nameof(CoalescedFillPreviewFrames),
            CoalescedFrameBudgetMicroseconds,
            "C671 REQ-VER-037",
            bench.CoalescedFillPreviewFrames) with
        {
            Setup = bench.Setup,
            OperationsPerInvoke = FramesPerInvoke,
        };
    }

    /// <summary>Builds the one-shape project whose fill the preview mutates (the old <c>[GlobalSetup]</c>).</summary>
    public void Setup()
    {
        _shape = new ShapeLayer
        {
            Id = "paint-preview-shape",
            Name = "Fill",
            ShapeType = "rectangle",
            Transform = new LayerTransformModel
            {
                X = 120,
                Y = 80,
                Width = 640,
                Height = 360,
                Opacity = 1,
            },
            Style = new ShapeStyleModel
            {
                Fill = "#1D4ED8",
                Stroke = "#FFFFFF",
                StrokeWidth = 2,
                FillOpacity = 1,
            },
            Fills =
            [
                new LayerFillModel
                {
                    Id = "fill-0",
                    Kind = "solid",
                    Color = "#1D4ED8",
                    Opacity = 1,
                    Enabled = true,
                },
            ],
        };

        _project = new PresentationProject
        {
            SourcePath = "C:/benchmarks/paint-preview.cpres",
            Manifest = new PresentationManifest
            {
                PresentationId = "paint-preview",
                Title = "Paint Preview",
                UpdatedAt = "2026-09-18T00:00:00Z",
                SlideSize = new SlideSizeDto { Width = 1920, Height = 1080 },
            },
            Slides =
            [
                new PresentationSlide
                {
                    Id = "paint-preview-slide",
                    UpdatedAt = "2026-09-18T00:00:00Z",
                    Background = new TransparentSlideBackground(),
                    Layers = [_shape],
                },
            ],
        };
    }

    /// <summary>Measured: 60 display frames; each applies 4 fill samples, then one Editor compile and paint-run plan. Time is per frame.</summary>
    public int CoalescedFillPreviewFrames()
    {
        int checksum = 0;
        for (int frame = 0; frame < FramesPerInvoke; frame++)
        {
            for (int sample = 0; sample < SamplesPerFrame; sample++)
                ApplyFillSample(_tick++);

            SlideScene scene = CompileEditor();
            checksum += scene.Nodes.Count;
            checksum += SlidePaintRunPlanner.Plan(scene).Count;
        }

        return checksum;
    }

    private void ApplyFillSample(int tick)
    {
        string hex = CssHexColor.FormatRgb((byte)(tick & 0xFF), 78, 216);
        _shape.Fills![0].Color = hex;
        _shape.Style.Fill = hex;
    }

    private SlideScene CompileEditor()
    {
        return _compiler.Compile(new SceneCompileRequest
        {
            Project = _project,
            Slide = _project.Slides[0],
            Intent = RenderIntent.Editor,
        }).Scene;
    }
}
