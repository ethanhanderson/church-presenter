using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-design-authoring")]
public sealed class FontFamilyClassifierTests
{
    [Theory]
    [InlineData(true, true, "2,11,0,0", FontFamilyCategory.Symbol)]
    [InlineData(false, false, "5,0", FontFamilyCategory.Symbol)]
    [InlineData(false, true, "2,2,0,0", FontFamilyCategory.Monospace)]
    [InlineData(false, false, "2,11,0,9", FontFamilyCategory.Monospace)]
    [InlineData(false, false, "3,0,0,9", FontFamilyCategory.Script)]
    [InlineData(false, false, "2,16", FontFamilyCategory.Script)]
    [InlineData(false, false, "4,0", FontFamilyCategory.Display)]
    [InlineData(false, false, "2,2", FontFamilyCategory.Serif)]
    [InlineData(false, false, "2,8", FontFamilyCategory.Serif)]
    [InlineData(false, false, "2,10", FontFamilyCategory.Serif)]
    [InlineData(false, false, "2,11", FontFamilyCategory.SansSerif)]
    [InlineData(false, false, "2,14", FontFamilyCategory.SansSerif)]
    [InlineData(false, false, "2,15", FontFamilyCategory.SansSerif)]
    [InlineData(false, false, "2,0", FontFamilyCategory.Other)]
    [InlineData(false, false, "2,1", FontFamilyCategory.Other)]
    [InlineData(false, false, "0", FontFamilyCategory.Other)]
    [InlineData(false, false, "", FontFamilyCategory.Other)]
    public void Classify_UsesSymbolMonoAndPanose_AUTH_083(
        bool isSymbolFont,
        bool isMonospaced,
        string panoseText,
        FontFamilyCategory expected)
    {
        byte[] panose = string.IsNullOrEmpty(panoseText)
            ? []
            : panoseText.Split(',').Select(byte.Parse).ToArray();

        FontFamilyClassifier.Classify(isSymbolFont, isMonospaced, panose).Should().Be(expected);
    }
}
