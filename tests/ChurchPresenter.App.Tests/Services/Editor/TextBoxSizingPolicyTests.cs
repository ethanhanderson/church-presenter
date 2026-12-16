using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class TextBoxSizingPolicyTests
{
    [TestMethod]
    public void Parse_Missing_IsFixed_AUTH_086()
    {
        Assert.AreEqual(TextBoxSizing.Fixed, TextBoxSizingPolicy.Parse(null));
        Assert.AreEqual(TextBoxSizing.Fixed, TextBoxSizingPolicy.Parse(""));
        Assert.AreEqual(TextBoxSizing.AutoHeight, TextBoxSizingPolicy.Parse("autoHeight"));
    }

    [TestMethod]
    public void ScaleLabel_FitBox_AUTH_086()
    {
        Assert.AreEqual(TextScaleCatalog.ShrinkLabel, TextScaleCatalog.Label("shrinkToFit"));
        Assert.AreEqual(TextScaleCatalog.NoneLabel, TextScaleCatalog.Label("auto"));
        Assert.AreEqual("fitBoxToText", TextScaleCatalog.ToDocument(TextScaleCatalog.FitBoxLabel));
        Assert.IsTrue(TextScaleCatalog.IsFitBox("fitBoxToText"));
    }

    [TestMethod]
    public void Fit_AutoHeight_KeepsWidthAndTop_AUTH_086()
    {
        TextBoxSizingPolicy.FittedBox box = TextBoxSizingPolicy.Fit(
            TextBoxSizing.AutoHeight,
            "center",
            x: 100,
            y: 200,
            width: 400,
            height: 80,
            padding: 2,
            blockWidth: 300,
            blockHeight: 140);

        Assert.AreEqual<double>(100, box.X);
        Assert.AreEqual<double>(200, box.Y);
        Assert.AreEqual<double>(400, box.Width);
        Assert.AreEqual<double>(144, box.Height);
    }

    [TestMethod]
    public void Fit_AutoWidth_PinsCenter_AUTH_086()
    {
        TextBoxSizingPolicy.FittedBox box = TextBoxSizingPolicy.Fit(
            TextBoxSizing.AutoWidth,
            "center",
            x: 100,
            y: 40,
            width: 200,
            height: 50,
            padding: 0,
            blockWidth: 80,
            blockHeight: 20);

        Assert.AreEqual<double>(80, box.Width);
        Assert.AreEqual<double>(160, box.X);
        Assert.AreEqual<double>(40, box.Y);
        Assert.AreEqual<double>(20, box.Height);
    }

    [TestMethod]
    public void Fit_Fixed_KeepsTheBox_AUTH_086()
    {
        TextBoxSizingPolicy.FittedBox box = TextBoxSizingPolicy.Fit(
            TextBoxSizing.Fixed,
            "left",
            x: 10,
            y: 20,
            width: 30,
            height: 40,
            padding: 2,
            blockWidth: 500,
            blockHeight: 500);

        Assert.AreEqual(new TextBoxSizingPolicy.FittedBox(10, 20, 30, 40), box);
    }
}
