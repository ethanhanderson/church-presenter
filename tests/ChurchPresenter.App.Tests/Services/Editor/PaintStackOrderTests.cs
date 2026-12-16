using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-slide-objects")]
[TestClass]
public sealed class PaintStackOrderTests
{
    [TestMethod]
    public void BottomToTop_PaintsLastIndexFirst_REQ_OBJ_010()
    {
        Assert.AreSequenceEqual(new string[] { "C", "B", "A" }, PaintStackOrder.BottomToTop(["A", "B", "C"]));
    }
}
