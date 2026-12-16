using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class EditorNumericPrecisionTests
{
    [TestMethod]
    public void RoundInspectorDecimal_ClampsToTwoPlaces_REQ_EDT_023()
    {
        Assert.AreEqual(1.23, EditorNumericPrecision.RoundInspectorDecimal(1.234));
        Assert.AreEqual(1.24, EditorNumericPrecision.RoundInspectorDecimal(1.235));
        Assert.AreEqual(-1.24, EditorNumericPrecision.RoundInspectorDecimal(-1.235));
        Assert.AreEqual<double>(12, EditorNumericPrecision.RoundInspectorDecimal(12));
    }

    [TestMethod]
    public void RoundPresentationPixel_NearestWhole_REQ_SEL_046()
    {
        Assert.AreEqual<double>(100, EditorNumericPrecision.RoundPresentationPixel(100.4));
        Assert.AreEqual<double>(101, EditorNumericPrecision.RoundPresentationPixel(100.5));
        Assert.AreEqual<double>(-11, EditorNumericPrecision.RoundPresentationPixel(-10.5));
        Assert.AreEqual<double>(81, EditorNumericPrecision.RoundPresentationPixel(80.6));
        Assert.AreEqual<double>(10, EditorNumericPrecision.RoundPresentationPixel(10.4));
        Assert.AreEqual<double>(80, EditorNumericPrecision.RoundPresentationPixel(80));
    }

    [TestMethod]
    public void RoundOpacityUnit_MatchesPercentTwoDecimals_REQ_EDT_023()
    {
        Assert.AreEqual(0.1235, EditorNumericPrecision.RoundOpacityUnit(0.12345), 1e-9);
        Assert.AreEqual<double>(1, EditorNumericPrecision.RoundOpacityUnit(1.5));
    }
}
