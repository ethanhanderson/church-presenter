using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

[TestClass]
public sealed class StrokePaintOptionsTests
{
    [TestMethod]
    public void Default_miter_angle_maps_to_svg_miter_limit_four()
    {
        Assert.AreEqual(4f, StrokePaintOptions.MiterLimitFromAngleDegrees(StrokePaintOptions.DefaultMiterAngleDegrees), 0.02f);
    }

    [TestMethod]
    [DataRow(null, "round")]
    [DataRow("MITER", "miter")]
    [DataRow("bevel", "bevel")]
    [DataRow("rounded", "round")]
    public void NormalizeJoin_uses_legacy_round_when_missing(string? value, string expected)
    {
        Assert.AreEqual(expected, StrokePaintOptions.NormalizeJoin(value));
    }

    [TestMethod]
    [DataRow(null, "uniform")]
    [DataRow("wedge", "wedge")]
    [DataRow("quarter-taper", "quarterTaper")]
    [DataRow("mirrored_taper", "mirroredTaper")]
    public void NormalizeWidthProfile_defaults_to_uniform(string? value, string expected)
    {
        Assert.AreEqual(expected, StrokePaintOptions.NormalizeWidthProfile(value));
    }

    [TestMethod]
    public void WidthFactor_wedge_tapers_to_a_point()
    {
        Assert.AreEqual(1f, StrokePaintOptions.WidthFactor("wedge", reversed: false, 0), 0.001f);
        Assert.AreEqual(0f, StrokePaintOptions.WidthFactor("wedge", reversed: false, 1), 0.001f);
        Assert.AreEqual(0f, StrokePaintOptions.WidthFactor("wedge", reversed: true, 0), 0.001f);
    }

    [TestMethod]
    public void MirrorWidthProfile_swaps_one_sided_and_two_sided_tapers()
    {
        Assert.AreEqual("eye", StrokePaintOptions.MirrorWidthProfile("wedge"));
        Assert.AreEqual("wedge", StrokePaintOptions.MirrorWidthProfile("eye"));
        Assert.AreEqual("mirroredTaper", StrokePaintOptions.MirrorWidthProfile("taper"));
        Assert.AreEqual("uniform", StrokePaintOptions.MirrorWidthProfile("uniform"));
    }

    [TestMethod]
    public void Dashed_styles_are_detected()
    {
        Assert.IsFalse(StrokePaintOptions.IsDashed("solid"));
        Assert.IsTrue(StrokePaintOptions.IsDashed("squareDash"));
        Assert.IsTrue(StrokePaintOptions.IsUniformWidth(null));
    }
}
