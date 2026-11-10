using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-slide-objects")]
public sealed class VerticalTrimPolicyTests
{
    [Fact]
    public void CapHeight_RunsFromCapHeightToBaseline_REQ_OBJ_024()
    {
        VerticalTrimPolicy.Edges edges = VerticalTrimPolicy.CapHeight(
            firstBaseline: 18,
            capHeight: 14,
            lastBaseline: 18,
            blockHeight: 24);

        edges.Top.Should().Be(4);
        edges.Bottom.Should().Be(6);
        edges.BlockHeight.Should().Be(14);
    }

    [Fact]
    public void PlacedTop_FixedBox_UsesVerticalAlignment_REQ_OBJ_024()
    {
        var edges = new VerticalTrimPolicy.Edges(4, 2, 18);

        VerticalTrimPolicy.PlacedTop(10, 40, "top", edges).Should().Be(6);
        VerticalTrimPolicy.PlacedTop(10, 40, "middle", edges).Should().Be(17);
        VerticalTrimPolicy.PlacedTop(10, 40, "bottom", edges).Should().Be(28);
    }

    [Fact]
    public void PlacedTop_BottomAlignment_PutsBaselineOnTheBottomEdge_REQ_OBJ_024()
    {
        VerticalTrimPolicy.Edges edges = VerticalTrimPolicy.CapHeight(
            firstBaseline: 18,
            capHeight: 14,
            lastBaseline: 18,
            blockHeight: 24);

        double drawTop = VerticalTrimPolicy.PlacedTop(10, 40, "bottom", edges);
        (drawTop + 18).Should().Be(50);
    }

    [Fact]
    public void PlacedTop_HugBox_PinsCapToTheTopEdge_REQ_OBJ_024()
    {
        var edges = new VerticalTrimPolicy.Edges(4, 2, 18);

        VerticalTrimPolicy.PlacedTop(10, 18, "top", edges).Should().Be(6);
    }
}
