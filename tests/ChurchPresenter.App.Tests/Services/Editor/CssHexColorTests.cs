using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor-selection")]
public sealed class CssHexColorTests
{
    [Fact]
    public void FormatRgb_KnownBytes_UppercaseHash_REQ_SEL_042()
    {
        CssHexColor.FormatRgb(29, 78, 216).Should().Be("#1D4ED8");
        CssHexColor.FormatRgb(0, 0, 0).Should().Be("#000000");
        CssHexColor.FormatRgb(255, 255, 255).Should().Be("#FFFFFF");
    }

    [Fact]
    public void TryParseRgb_AndLerp_AUTH_083()
    {
        CssHexColor.TryParseRgb("#112233", out byte r, out byte g, out byte b).Should().BeTrue();
        r.Should().Be(0x11);
        g.Should().Be(0x22);
        b.Should().Be(0x33);
        CssHexColor.LerpRgb("#000000", "#FFFFFF", 0.5).Should().Be("#808080");
    }
}
