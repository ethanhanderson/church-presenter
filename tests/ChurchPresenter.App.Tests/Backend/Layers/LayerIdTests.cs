using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Layer id rules (I152, I157).</summary>
[TestClass]
public sealed class LayerIdTests
{
    [TestMethod]
    [DataRow("custom-lobby", true)]
    [DataRow("custom-a", true)]
    [DataRow("custom-", false)]
    [DataRow("Custom-lobby", false)]
    [DataRow("custom-lobby\n", false)]
    [DataRow("slide", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void I152_IsValidCustom_follows_the_pattern(string? value, bool expected) =>
        Assert.AreEqual(expected, LayerId.IsValidCustom(value));

    [TestMethod]
    public void I152_IsValidCustom_rejects_the_null_value_of_a_default_id() =>
        Assert.IsFalse(LayerId.IsValidCustom(default(LayerId).Value));

    [TestMethod]
    public void I152_IsValidCustom_rejects_41_characters_after_the_prefix() =>
        Assert.IsFalse(LayerId.IsValidCustom("custom-" + new string('a', 41)));

    [TestMethod]
    [DataRow("slide", "slide")]
    [DataRow("  SLIDE ", "slide")]
    [DataRow("LiveVideo", "live-video")]
    [DataRow("live_video", "live-video")]
    [DataRow("Live-Video", "live-video")]
    [DataRow("Announcements", "announcements")]
    [DataRow("LIVE_VIDEO", "live-video")]
    [DataRow("Custom-Lobby", "custom-lobby")]
    public void I157_TryNormalize_gives_the_canonical_id(string raw, string expected)
    {
        Assert.IsTrue(LayerId.TryNormalize(raw, out LayerId id));
        Assert.AreEqual(expected, id.Value);
    }

    [TestMethod]
    [DataRow("bad id")]
    [DataRow("--media--")]
    [DataRow("li-ve-video")]
    [DataRow("live__video")]
    [DataRow("live-video_")]
    [DataRow("custom-")]
    [DataRow("")]
    [DataRow(null)]
    public void I157_TryNormalize_rejects_unknown_text(string? raw) =>
        Assert.IsFalse(LayerId.TryNormalize(raw, out _));
}
