using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Output.Screens;

namespace ChurchPresenter.App.Tests.Services.Output.Screens;

/// <summary>Arrangement slot, validation, and canvas rules (INVARIANTS I149).</summary>
[TestClass]
public sealed class ScreenArrangementTests
{
    [TestMethod]
    public void I149_slot_count_follows_the_arrangement()
    {
        Assert.AreEqual(1, ScreenArrangement.Single.SlotCount);
        Assert.AreEqual(ScreenArrangement.MaxMirrorSlots, new ScreenArrangement(ScreenArrangementType.Mirror).SlotCount);
        Assert.AreEqual(6, new ScreenArrangement(ScreenArrangementType.Grouped, Rows: 2, Columns: 3).SlotCount);
        Assert.AreEqual(3, new ScreenArrangement(ScreenArrangementType.EdgeBlend, Columns: 3, OverlapPx: 100).SlotCount);
    }

    [TestMethod]
    public void I149_a_stage_screen_allows_single_and_mirror_only()
    {
        Assert.IsNull(ScreenArrangement.Single.Validate(OutputScreenKind.Stage, 1920));
        Assert.IsNull(new ScreenArrangement(ScreenArrangementType.Mirror).Validate(OutputScreenKind.Stage, 1920));
        Assert.IsNotNull(new ScreenArrangement(ScreenArrangementType.Grouped, 1, 2).Validate(OutputScreenKind.Stage, 1920));
        Assert.IsNotNull(new ScreenArrangement(ScreenArrangementType.EdgeBlend, 1, 2, 100).Validate(OutputScreenKind.Stage, 1920));
    }

    [TestMethod]
    public void I149_rows_columns_and_overlap_are_bounded()
    {
        Assert.IsNotNull(new ScreenArrangement(ScreenArrangementType.Grouped, 0, 2).Validate(OutputScreenKind.Audience, 1920));
        Assert.IsNotNull(new ScreenArrangement(ScreenArrangementType.Grouped, 5, 1).Validate(OutputScreenKind.Audience, 1920));
        Assert.IsNull(new ScreenArrangement(ScreenArrangementType.EdgeBlend, 1, 2, 960).Validate(OutputScreenKind.Audience, 1920));
        Assert.IsNotNull(new ScreenArrangement(ScreenArrangementType.EdgeBlend, 1, 2, 961).Validate(OutputScreenKind.Audience, 1920));
    }

    [TestMethod]
    public void I149_canvas_size_covers_the_whole_arrangement()
    {
        Assert.AreEqual(new PixelSize(1920, 1080), ScreenArrangement.Single.CanvasSize(1920, 1080));
        Assert.AreEqual(new PixelSize(3840, 2160), new ScreenArrangement(ScreenArrangementType.Grouped, 2, 2).CanvasSize(1920, 1080));
        Assert.AreEqual(new PixelSize(3640, 1080), new ScreenArrangement(ScreenArrangementType.EdgeBlend, 1, 2, 200).CanvasSize(1920, 1080));
    }
}
