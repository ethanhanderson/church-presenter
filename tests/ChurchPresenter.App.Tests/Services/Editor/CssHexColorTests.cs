using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class CssHexColorTests
{
    [TestMethod]
    public void FormatRgb_KnownBytes_UppercaseHash_REQ_SEL_042()
    {
        Assert.AreEqual("#1D4ED8", CssHexColor.FormatRgb(29, 78, 216));
        Assert.AreEqual("#000000", CssHexColor.FormatRgb(0, 0, 0));
        Assert.AreEqual("#FFFFFF", CssHexColor.FormatRgb(255, 255, 255));
    }

    [TestMethod]
    public void TryParseRgb_AndLerp_AUTH_083()
    {
        Assert.IsTrue(CssHexColor.TryParseRgb("#112233", out byte r, out byte g, out byte b));
        Assert.AreEqual<byte>(0x11, r);
        Assert.AreEqual<byte>(0x22, g);
        Assert.AreEqual<byte>(0x33, b);
        Assert.AreEqual("#808080", CssHexColor.LerpRgb("#000000", "#FFFFFF", 0.5));
    }
}
