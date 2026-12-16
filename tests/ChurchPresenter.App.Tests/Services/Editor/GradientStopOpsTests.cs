using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class GradientStopOpsTests
{
    [TestMethod]
    public void ReversePositions_MirrorsEachStop_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#FFFFFF", Position = 0, Opacity = 1 },
            new() { Color = "#000000", Position = 100, Opacity = 0.36 },
        ];

        GradientStopOps.ReversePositions(stops);

        Assert.AreEqual<double>(100, stops[0].Position);
        Assert.AreEqual<double>(0, stops[1].Position);
        Assert.AreEqual(0.36, stops[1].Opacity);
    }

    [TestMethod]
    public void RotateAngle_AddsNinetyMod360_AUTH_083()
    {
        Assert.AreEqual<double>(180, GradientStopOps.RotateAngle(90));
        Assert.AreEqual<double>(30, GradientStopOps.RotateAngle(300));
        Assert.AreEqual<double>(180, GradientStopOps.RotateAngle(null));
    }

    [TestMethod]
    public void TryRemoveAt_KeepsMinimumTwoStops_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#FFFFFF", Position = 0 },
            new() { Color = "#000000", Position = 100 },
        ];

        Assert.IsFalse(GradientStopOps.TryRemoveAt(stops, 0));
        Assert.HasCount(2, stops);

        stops.Add(new GradientStop { Color = "#FF0000", Position = 50 });
        Assert.IsTrue(GradientStopOps.TryRemoveAt(stops, 1));
        Assert.HasCount(2, stops);
    }

    [TestMethod]
    public void InsertAt_SamplesNeighborColorAndOpacity_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#000000", Position = 0, Opacity = 1 },
            new() { Color = "#FFFFFF", Position = 100, Opacity = 0 },
        ];

        int index = GradientStopOps.InsertAt(stops, 50, "#FF0000");

        Assert.AreEqual(1, index);
        Assert.HasCount(3, stops);
        Assert.AreEqual<double>(50, stops[1].Position);
        Assert.AreEqual("#808080", stops[1].Color);
        Assert.AreEqual(0.5, stops[1].Opacity);
    }

    [TestMethod]
    public void LargestGapMidpoint_UsesWidestInterval_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#FFFFFF", Position = 0 },
            new() { Color = "#000000", Position = 20 },
        ];

        Assert.AreEqual<double>(60, GradientStopOps.LargestGapMidpoint(stops));
    }
}
