using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Output.Screens;

namespace ChurchPresenter.App.Tests.Services.Output.Screens;

/// <summary>Per-slot viewport and edge-blend rules (INVARIANTS I151).</summary>
[TestClass]
public sealed class ScreenViewportCalculatorTests
{
    [TestMethod]
    public void I151_single_and_mirror_slots_show_the_full_surface_without_a_fade()
    {
        OutputScreen mirror = new() { Id = "audience", ScreenType = OutputScreenType.Mirror, RenderSize = PixelSize.FullHd };

        Assert.AreEqual(ScreenViewport.Full, ScreenViewportCalculator.Compute(mirror, 0));
        Assert.AreEqual(ScreenViewport.Full, ScreenViewportCalculator.Compute(mirror, 3));
    }

    [TestMethod]
    public void I151_grouped_slots_are_row_major_grid_cells()
    {
        OutputScreen grouped = new()
        {
            Id = "wall",
            ScreenType = OutputScreenType.Grouped,
            Grid = new ScreenGridSpec(2, 2, 0, []),
            RenderSize = new PixelSize(3840, 2160),
        };

        ScreenViewport slot3 = ScreenViewportCalculator.Compute(grouped, 3);

        Assert.AreEqual(0.5, slot3.X);
        Assert.AreEqual(0.5, slot3.Y);
        Assert.AreEqual(0.5, slot3.Width);
        Assert.AreEqual(0.5, slot3.Height);
    }

    [TestMethod]
    public void I151_edge_blend_fades_only_on_inner_edges()
    {
        OutputScreen blend = new()
        {
            Id = "wide",
            ScreenType = OutputScreenType.EdgeBlend,
            EdgeBlend = new EdgeBlendSpec(200, EdgeBlendMode.Linear, 1, 1, 0) { Columns = 3, CellWidth = 1920 },
            RenderSize = new PixelSize(5360, 1080),
        };

        ScreenViewport first = ScreenViewportCalculator.Compute(blend, 0);
        ScreenViewport middle = ScreenViewportCalculator.Compute(blend, 1);
        ScreenViewport last = ScreenViewportCalculator.Compute(blend, 2);

        Assert.AreEqual(0, first.BlendLeft);
        Assert.IsGreaterThan(0, first.BlendRight);
        Assert.IsGreaterThan(0, middle.BlendLeft);
        Assert.IsGreaterThan(0, middle.BlendRight);
        Assert.IsGreaterThan(0, last.BlendLeft);
        Assert.AreEqual(0, last.BlendRight);
    }

    [TestMethod]
    public void I151_edge_blend_columns_start_at_the_overlap_adjusted_offset()
    {
        OutputScreen blend = new()
        {
            Id = "wide",
            ScreenType = OutputScreenType.EdgeBlend,
            EdgeBlend = new EdgeBlendSpec(200, EdgeBlendMode.Linear, 1, 1, 0) { Columns = 2, CellWidth = 1920 },
            RenderSize = new PixelSize(3640, 1080),
        };

        ScreenViewport second = ScreenViewportCalculator.Compute(blend, 1);

        Assert.AreEqual(1720.0 / 3640, second.X, 1e-9);
        Assert.AreEqual(1920.0 / 3640, second.Width, 1e-9);
        Assert.AreEqual(200.0 / 1920, second.BlendLeft, 1e-9);
        Assert.AreEqual(0, second.BlendRight);
    }

    [TestMethod]
    public void I151_an_edge_blend_spec_without_columns_shows_the_full_surface()
    {
        OutputScreen blend = new()
        {
            Id = "wide",
            ScreenType = OutputScreenType.EdgeBlend,
            EdgeBlend = new EdgeBlendSpec(200, EdgeBlendMode.Linear, 1, 1, 0),
        };

        Assert.AreEqual(ScreenViewport.Full, ScreenViewportCalculator.Compute(blend, 0));
    }

    [TestMethod]
    public void I149_calculator_canvas_size_matches_the_arrangement()
    {
        ScreenArrangement arrangement = new(ScreenArrangementType.EdgeBlend, 1, 3, 200);

        Assert.AreEqual(arrangement.CanvasSize(1920, 1080), ScreenViewportCalculator.CanvasSize(arrangement, 1920, 1080));
    }
}
