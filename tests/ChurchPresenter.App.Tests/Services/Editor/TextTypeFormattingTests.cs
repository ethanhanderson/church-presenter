using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-slide-objects")]
public sealed class TextTypeFormattingTests
{
    [Fact]
    public void Prepare_PrefixesBulletsAndNumbers_REQ_OBJ_024()
    {
        var bullets = new SceneTextTypeSettings { ListStyle = "bullet" };
        TextTypeFormatting.Prepare("One\nTwo", bullets, 100, null).Text.Should().Be("• One\n• Two");

        var numbers = new SceneTextTypeSettings { ListStyle = "numbered" };
        TextTypeFormatting.Prepare("One\nTwo", numbers, 100, null).Text.Should().Be("1. One\n2. Two");
    }

    [Fact]
    public void Prepare_InsertsParagraphSpacer_REQ_OBJ_024()
    {
        var type = new SceneTextTypeSettings { ParagraphSpacing = 12 };
        TextTypeFormatting.PreparedText prepared = TextTypeFormatting.Prepare("One\nTwo", type, 100, null);
        prepared.Text.Should().Be("One\n\u00A0Two");
        prepared.SpacerIndexes.Should().Equal(4);
    }

    [Fact]
    public void Prepare_PrettyPullsOrphanWord_REQ_OBJ_024()
    {
        var type = new SceneTextTypeSettings { WrapStyle = "pretty" };
        string prepared = TextTypeFormatting.Prepare(
            "aa bb cc",
            type,
            26,
            static sample => sample.Length * 5d).Text;

        prepared.Should().Contain("bb cc");
    }

    [Theory]
    [InlineData("smallCaps", "Ab")]
    [InlineData("smallCapsForced", "Ab")]
    [InlineData("uppercase", "AB")]
    [InlineData("lowercase", "ab")]
    public void Capitalization_KeepsSmallCapsCharacters_REQ_OBJ_024(string mode, string expected)
    {
        TextCapitalizationExtensions.Apply("Ab", TextCapitalizationExtensions.Parse(mode)).Should().Be(expected);
    }
}
