using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class FontFamilyClassifierTests
{
    [TestMethod]
    [DataRow(true, true, "2,11,0,0", FontFamilyCategory.Symbol)]
    [DataRow(false, false, "5,0", FontFamilyCategory.Symbol)]
    [DataRow(false, true, "2,2,0,0", FontFamilyCategory.Monospace)]
    [DataRow(false, false, "2,11,0,9", FontFamilyCategory.Monospace)]
    [DataRow(false, false, "3,0,0,9", FontFamilyCategory.Script)]
    [DataRow(false, false, "2,16", FontFamilyCategory.Script)]
    [DataRow(false, false, "4,0", FontFamilyCategory.Display)]
    [DataRow(false, false, "2,2", FontFamilyCategory.Serif)]
    [DataRow(false, false, "2,8", FontFamilyCategory.Serif)]
    [DataRow(false, false, "2,10", FontFamilyCategory.Serif)]
    [DataRow(false, false, "2,11", FontFamilyCategory.SansSerif)]
    [DataRow(false, false, "2,14", FontFamilyCategory.SansSerif)]
    [DataRow(false, false, "2,15", FontFamilyCategory.SansSerif)]
    [DataRow(false, false, "2,0", FontFamilyCategory.Other)]
    [DataRow(false, false, "2,1", FontFamilyCategory.Other)]
    [DataRow(false, false, "0", FontFamilyCategory.Other)]
    [DataRow(false, false, "", FontFamilyCategory.Other)]
    public void Classify_UsesSymbolMonoAndPanose_AUTH_083(
        bool isSymbolFont,
        bool isMonospaced,
        string panoseText,
        FontFamilyCategory expected)
    {
        byte[] panose = string.IsNullOrEmpty(panoseText)
            ? []
            : panoseText.Split(',').Select(byte.Parse).ToArray();

        Assert.AreEqual(expected, FontFamilyClassifier.Classify(isSymbolFont, isMonospaced, panose));
    }
}
