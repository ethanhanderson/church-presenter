using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class PaintStackReorderTests
{
    [TestMethod]
    public void TryApply_PermutesItems_AUTH_083()
    {
        List<string> items = ["A", "B", "C"];

        Assert.IsTrue(PaintStackReorder.TryApply(items, [1, 0, 2]));

        Assert.AreSequenceEqual(new string[] { "B", "A", "C" }, items);
    }

    [TestMethod]
    public void TryApply_RejectsIdentityAndInvalidMaps_AUTH_083()
    {
        List<string> items = ["A", "B"];

        Assert.IsFalse(PaintStackReorder.TryApply(items, [0, 1]));
        Assert.AreSequenceEqual(new string[] { "A", "B" }, items);

        Assert.IsFalse(PaintStackReorder.TryApply(items, [0]));
        Assert.IsFalse(PaintStackReorder.TryApply(items, [0, 0]));
        Assert.IsFalse(PaintStackReorder.TryApply(items, [2, 0]));
        Assert.IsFalse(PaintStackReorder.TryApply(["A"], [0]));
    }
}
