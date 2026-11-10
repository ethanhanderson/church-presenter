using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-slide-objects")]
public sealed class PaintStackOrderTests
{
    [Fact]
    public void BottomToTop_PaintsLastIndexFirst_REQ_OBJ_010()
    {
        PaintStackOrder.BottomToTop(["A", "B", "C"]).Should().Equal("C", "B", "A");
    }
}
