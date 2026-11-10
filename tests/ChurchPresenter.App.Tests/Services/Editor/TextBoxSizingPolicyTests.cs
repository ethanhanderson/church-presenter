using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-design-authoring")]
public sealed class TextBoxSizingPolicyTests
{
    [Fact]
    public void Parse_Missing_IsFixed_AUTH_086()
    {
        TextBoxSizingPolicy.Parse(null).Should().Be(TextBoxSizing.Fixed);
        TextBoxSizingPolicy.Parse("").Should().Be(TextBoxSizing.Fixed);
        TextBoxSizingPolicy.Parse("autoHeight").Should().Be(TextBoxSizing.AutoHeight);
    }

    [Fact]
    public void ScaleLabel_FitBox_AUTH_086()
    {
        TextScaleCatalog.Label("shrinkToFit").Should().Be(TextScaleCatalog.ShrinkLabel);
        TextScaleCatalog.Label("auto").Should().Be(TextScaleCatalog.NoneLabel);
        TextScaleCatalog.ToDocument(TextScaleCatalog.FitBoxLabel).Should().Be("fitBoxToText");
        TextScaleCatalog.IsFitBox("fitBoxToText").Should().BeTrue();
    }

    [Fact]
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

        box.X.Should().Be(100);
        box.Y.Should().Be(200);
        box.Width.Should().Be(400);
        box.Height.Should().Be(144);
    }

    [Fact]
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

        box.Width.Should().Be(80);
        box.X.Should().Be(160);
        box.Y.Should().Be(40);
        box.Height.Should().Be(20);
    }

    [Fact]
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

        box.Should().Be(new TextBoxSizingPolicy.FittedBox(10, 20, 30, 40));
    }
}
