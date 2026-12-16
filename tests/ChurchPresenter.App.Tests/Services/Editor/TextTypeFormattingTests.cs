using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-slide-objects")]
[TestClass]
public sealed class TextTypeFormattingTests
{
    [TestMethod]
    public void Prepare_PrefixesBulletsAndNumbers_REQ_OBJ_024()
    {
        var bullets = new SceneTextTypeSettings { ListStyle = "bullet" };
        Assert.AreEqual("• One\n• Two", TextTypeFormatting.Prepare("One\nTwo", bullets, 100, null).Text);

        var numbers = new SceneTextTypeSettings { ListStyle = "numbered" };
        Assert.AreEqual("1. One\n2. Two", TextTypeFormatting.Prepare("One\nTwo", numbers, 100, null).Text);
    }

    [TestMethod]
    public void Prepare_InsertsParagraphSpacer_REQ_OBJ_024()
    {
        var type = new SceneTextTypeSettings { ParagraphSpacing = 12 };
        TextTypeFormatting.PreparedText prepared = TextTypeFormatting.Prepare("One\nTwo", type, 100, null);
        Assert.AreEqual("One\n\u00A0Two", prepared.Text);
        Assert.AreSequenceEqual(new int[] { 4 }, prepared.SpacerIndexes);
    }

    [TestMethod]
    public void Prepare_PrettyPullsOrphanWord_REQ_OBJ_024()
    {
        var type = new SceneTextTypeSettings { WrapStyle = "pretty" };
        string prepared = TextTypeFormatting.Prepare(
            "aa bb cc",
            type,
            26,
            static sample => sample.Length * 5d).Text;

        Assert.Contains("bb cc", prepared);
    }

    [TestMethod]
    [DataRow("smallCaps", "Ab")]
    [DataRow("smallCapsForced", "Ab")]
    [DataRow("uppercase", "AB")]
    [DataRow("lowercase", "ab")]
    public void Capitalization_KeepsSmallCapsCharacters_REQ_OBJ_024(string mode, string expected)
    {
        Assert.AreEqual(expected, TextCapitalizationExtensions.Apply("Ab", TextCapitalizationExtensions.Parse(mode)));
    }
}
