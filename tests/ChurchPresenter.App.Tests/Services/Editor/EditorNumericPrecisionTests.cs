using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class EditorNumericPrecisionTests
{
    [Fact]
    public void RoundInspectorDecimal_ClampsToTwoPlaces_REQ_EDT_023()
    {
        EditorNumericPrecision.RoundInspectorDecimal(1.234).Should().Be(1.23);
        EditorNumericPrecision.RoundInspectorDecimal(1.235).Should().Be(1.24);
        EditorNumericPrecision.RoundInspectorDecimal(-1.235).Should().Be(-1.24);
        EditorNumericPrecision.RoundInspectorDecimal(12).Should().Be(12);
    }

    [Fact]
    public void RoundPresentationPixel_NearestWhole_REQ_SEL_046()
    {
        EditorNumericPrecision.RoundPresentationPixel(100.4).Should().Be(100);
        EditorNumericPrecision.RoundPresentationPixel(100.5).Should().Be(101);
        EditorNumericPrecision.RoundPresentationPixel(-10.5).Should().Be(-11);
        EditorNumericPrecision.RoundPresentationPixel(80.6).Should().Be(81);
        EditorNumericPrecision.RoundPresentationPixel(10.4).Should().Be(10);
        EditorNumericPrecision.RoundPresentationPixel(80).Should().Be(80);
    }

    [Fact]
    public void RoundOpacityUnit_MatchesPercentTwoDecimals_REQ_EDT_023()
    {
        EditorNumericPrecision.RoundOpacityUnit(0.12345).Should().BeApproximately(0.1235, 1e-9);
        EditorNumericPrecision.RoundOpacityUnit(1.5).Should().Be(1);
    }
}
