using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-slide-objects")]
[TestClass]
public sealed class VerticalTrimPolicyTests
{
    [TestMethod]
    public void CapHeight_RunsFromCapHeightToBaseline_REQ_OBJ_024()
    {
        VerticalTrimPolicy.Edges edges = VerticalTrimPolicy.CapHeight(
            firstBaseline: 18,
            capHeight: 14,
            lastBaseline: 18,
            blockHeight: 24);

        Assert.AreEqual<double>(4, edges.Top);
        Assert.AreEqual<double>(6, edges.Bottom);
        Assert.AreEqual<double>(14, edges.BlockHeight);
    }

    [TestMethod]
    public void PlacedTop_FixedBox_UsesVerticalAlignment_REQ_OBJ_024()
    {
        var edges = new VerticalTrimPolicy.Edges(4, 2, 18);

        Assert.AreEqual<double>(6, VerticalTrimPolicy.PlacedTop(10, 40, "top", edges));
        Assert.AreEqual<double>(17, VerticalTrimPolicy.PlacedTop(10, 40, "middle", edges));
        Assert.AreEqual<double>(28, VerticalTrimPolicy.PlacedTop(10, 40, "bottom", edges));
    }

    [TestMethod]
    public void PlacedTop_BottomAlignment_PutsBaselineOnTheBottomEdge_REQ_OBJ_024()
    {
        VerticalTrimPolicy.Edges edges = VerticalTrimPolicy.CapHeight(
            firstBaseline: 18,
            capHeight: 14,
            lastBaseline: 18,
            blockHeight: 24);

        double drawTop = VerticalTrimPolicy.PlacedTop(10, 40, "bottom", edges);
        Assert.AreEqual<double>(50, (drawTop + 18));
    }

    [TestMethod]
    public void PlacedTop_HugBox_PinsCapToTheTopEdge_REQ_OBJ_024()
    {
        var edges = new VerticalTrimPolicy.Edges(4, 2, 18);

        Assert.AreEqual<double>(6, VerticalTrimPolicy.PlacedTop(10, 18, "top", edges));
    }
}
