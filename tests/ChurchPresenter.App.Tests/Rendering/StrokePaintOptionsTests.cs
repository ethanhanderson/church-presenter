using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

public sealed class StrokePaintOptionsTests
{
    [Fact]
    public void Default_miter_angle_maps_to_svg_miter_limit_four()
    {
        StrokePaintOptions.MiterLimitFromAngleDegrees(StrokePaintOptions.DefaultMiterAngleDegrees)
            .Should()
            .BeApproximately(4f, 0.02f);
    }

    [Theory]
    [InlineData(null, "round")]
    [InlineData("MITER", "miter")]
    [InlineData("bevel", "bevel")]
    [InlineData("rounded", "round")]
    public void NormalizeJoin_uses_legacy_round_when_missing(string? value, string expected)
    {
        StrokePaintOptions.NormalizeJoin(value).Should().Be(expected);
    }

    [Theory]
    [InlineData(null, "uniform")]
    [InlineData("wedge", "wedge")]
    [InlineData("quarter-taper", "quarterTaper")]
    [InlineData("mirrored_taper", "mirroredTaper")]
    public void NormalizeWidthProfile_defaults_to_uniform(string? value, string expected)
    {
        StrokePaintOptions.NormalizeWidthProfile(value).Should().Be(expected);
    }

    [Fact]
    public void WidthFactor_wedge_tapers_to_a_point()
    {
        StrokePaintOptions.WidthFactor("wedge", reversed: false, 0).Should().BeApproximately(1f, 0.001f);
        StrokePaintOptions.WidthFactor("wedge", reversed: false, 1).Should().BeApproximately(0f, 0.001f);
        StrokePaintOptions.WidthFactor("wedge", reversed: true, 0).Should().BeApproximately(0f, 0.001f);
    }

    [Fact]
    public void MirrorWidthProfile_swaps_one_sided_and_two_sided_tapers()
    {
        StrokePaintOptions.MirrorWidthProfile("wedge").Should().Be("eye");
        StrokePaintOptions.MirrorWidthProfile("eye").Should().Be("wedge");
        StrokePaintOptions.MirrorWidthProfile("taper").Should().Be("mirroredTaper");
        StrokePaintOptions.MirrorWidthProfile("uniform").Should().Be("uniform");
    }

    [Fact]
    public void Dashed_styles_are_detected()
    {
        StrokePaintOptions.IsDashed("solid").Should().BeFalse();
        StrokePaintOptions.IsDashed("squareDash").Should().BeTrue();
        StrokePaintOptions.IsUniformWidth(null).Should().BeTrue();
    }
}
