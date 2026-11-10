using ChurchPresenter.Services.Documents;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Documents;

[Trait("Spec", "spec-design-authoring")]
public sealed class PresentationInfoMutationTests
{
    [Fact]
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

        project.Manifest.Copyright.Should().NotBeNull();
        project.Manifest.Copyright!.Title.Should().Be("Holy Holy Holy");
        project.Manifest.Copyright.Authors.Should().Equal("Reginald Heber");
        project.Manifest.Copyright.Year.Should().Be("1826");
        project.Manifest.Copyright.LicenseText.Should().Be("Public domain");
        project.Manifest.Copyright.CcliNumber.Should().Be("12345");
        project.Manifest.Copyright.ShowOnScreen.Should().BeTrue();
        project.Manifest.Background.Should().BeOfType<SolidSlideBackground>()
            .Which.Color.Should().Be("#FF0000");
        project.Slides[0].Background.Should().BeSameAs(slideOverride);
        project.Slides[1].Background.Should().BeNull();
    }

    [Fact]
    public void Apply_does_not_require_a_network_AUTH_007()
    {
        var project = new PresentationProject { Manifest = new PresentationManifest { Title = "Song" } };

        PresentationInfoMutation.Apply(project, new PresentationInfoState
        {
            Copyright = new PresentationCopyrightInfo { Title = "Local only", CcliNumber = "99" },
        });

        project.Manifest.Copyright!.CcliNumber.Should().Be("99");
        project.Manifest.Copyright.Title.Should().Be("Local only");
    }
}
