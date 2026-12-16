using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.App.Tests.Services.Documents;

[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class PresentationInfoMutationTests
{
    [TestMethod]
    public void Apply_writes_copyright_without_rewriting_slide_backgrounds_AUTH_082_AC_024()
    {
        var slideOverride = new SolidSlideBackground { Color = "#112233" };
        var inheritingSlide = new PresentationSlide { Id = "slide-b" };
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest { Title = "Welcome" },
            Slides =
            [
                new PresentationSlide { Id = "slide-a", Background = slideOverride },
                inheritingSlide,
            ],
        };

        PresentationInfoMutation.Apply(project, new PresentationInfoState
        {
            Copyright = new PresentationCopyrightInfo
            {
                Title = "Holy Holy Holy",
                Authors = ["Reginald Heber"],
                Year = "1826",
                LicenseText = "Public domain",
                CcliNumber = "12345",
                ShowOnScreen = true,
            },
            Background = new SolidSlideBackground { Color = "#FF0000" },
        });

        Assert.IsNotNull(project.Manifest.Copyright);
        Assert.AreEqual("Holy Holy Holy", project.Manifest.Copyright!.Title);
        Assert.AreSequenceEqual(new string[] { "Reginald Heber" }, project.Manifest.Copyright.Authors);
        Assert.AreEqual("1826", project.Manifest.Copyright.Year);
        Assert.AreEqual("Public domain", project.Manifest.Copyright.LicenseText);
        Assert.AreEqual("12345", project.Manifest.Copyright.CcliNumber);
        Assert.IsTrue(project.Manifest.Copyright.ShowOnScreen);
        Assert.AreEqual("#FF0000", Assert.IsExactInstanceOfType<SolidSlideBackground>(project.Manifest.Background).Color);
        Assert.AreSame(slideOverride, project.Slides[0].Background);
        Assert.IsNull(project.Slides[1].Background);
    }

    [TestMethod]
    public void Apply_does_not_require_a_network_AUTH_007()
    {
        var project = new PresentationProject { Manifest = new PresentationManifest { Title = "Song" } };

        PresentationInfoMutation.Apply(project, new PresentationInfoState
        {
            Copyright = new PresentationCopyrightInfo { Title = "Local only", CcliNumber = "99" },
        });

        Assert.AreEqual("99", project.Manifest.Copyright!.CcliNumber);
        Assert.AreEqual("Local only", project.Manifest.Copyright.Title);
    }
}
