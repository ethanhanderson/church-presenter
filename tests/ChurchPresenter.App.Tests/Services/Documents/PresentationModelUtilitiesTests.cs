
namespace ChurchPresenter.App.Tests.Services.Documents;

[TestClass]
public sealed class PresentationModelUtilitiesTests
{
    [TestMethod]
    public void CreateSlide_creates_transparent_blank_slide_without_content()
    {
        var slide = PresentationModelUtilities.CreateSlide("blank");

        Assert.IsExactInstanceOfType<TransparentSlideBackground>(slide.Background);
        Assert.IsEmpty(slide.Layers);
        Assert.IsEmpty(slide.TextBlocks);
    }

    [TestMethod]
    public void ReconcileArrangement_allows_presentation_without_slides()
    {
        var project = new PresentationProject
        {
            Slides = [],
            Arrangement = new PresentationArrangement
            {
                Order = ["deleted-slide"],
                Sections =
                [
                    new SectionGroup
                    {
                        Id = "deleted-section",
                        Section = "verse",
                        Label = "Verse",
                        SlideIds = ["deleted-slide"],
                    },
                ],
            },
        };

        PresentationModelUtilities.ReconcileArrangement(project);

        Assert.IsEmpty(project.Slides);
        Assert.IsEmpty(project.Arrangement.Order);
        Assert.IsEmpty(project.Arrangement.Sections);
        Assert.IsEmpty(Assert.ContainsSingle(arrangement => arrangement.IsNatural, project.Arrangement.Arrangements).Groups);
    }

    [TestMethod]
    public void BuildPlaybackSequence_falls_back_to_natural_sequence_when_section_group_ids_are_duplicated()
    {
        var project = new PresentationProject
        {
            Slides =
            [
                new PresentationSlide { Id = "slide-intro", Section = "intro" },
                new PresentationSlide { Id = "slide-verse-1", Section = "verse", SectionIndex = 0 },
                new PresentationSlide { Id = "slide-verse-2", Section = "verse", SectionIndex = 1 },
            ],
            Arrangement = new PresentationArrangement
            {
                ActiveArrangementId = "default",
                Sections =
                [
                    new SectionGroup
                    {
                        Id = "intro-group",
                        Section = "intro",
                        Label = "Intro",
                        SlideIds = ["slide-intro"],
                    },
                    new SectionGroup
                    {
                        Id = "verse-group",
                        Section = "verse",
                        Label = "Verse",
                        SlideIds = ["slide-verse-1"],
                    },
                    new SectionGroup
                    {
                        Id = "verse-group",
                        Section = "verse",
                        Label = "Verse",
                        SlideIds = ["slide-verse-2"],
                    },
                ],
                Arrangements =
                [
                    new NamedArrangement
                    {
                        Id = "natural",
                        Name = "Master",
                        IsNatural = true,
                        Groups =
                        [
                            new ArrangementGroupRef { SectionGroupId = "intro-group" },
                            new ArrangementGroupRef { SectionGroupId = "verse-group" },
                            new ArrangementGroupRef { SectionGroupId = "verse-group" },
                        ],
                    },
                    new NamedArrangement
                    {
                        Id = "default",
                        Name = "Default",
                        Groups = [new ArrangementGroupRef { SectionGroupId = "verse-group" }],
                    },
                ],
            },
        };

        var sequence = PresentationModelUtilities.BuildPlaybackSequence(project);

        Assert.IsNull(sequence.ActiveArrangementId);
        Assert.AreSequenceEqual(new string[] { "slide-intro", "slide-verse-1", "slide-verse-2" }, sequence.Instances.Select(instance => instance.SlideId));
        Assert.AreSequenceEqual(new string[] { "slide-intro", "slide-verse-1", "slide-verse-2" }, sequence.Instances.Select(instance => instance.InstanceKey));
    }

    [TestMethod]
    public void NormalizeSlide_trims_media_cue_display_names_and_normalizes_transitions()
    {
        var slide = new PresentationSlide
        {
            Id = "slide-1",
            MediaCues =
            [
                new SlideMediaCue
                {
                    Id = "cue-1",
                    MediaId = "media-1",
                    MediaType = "video",
                    DisplayName = " Walk In ",
                    Transition = new SlideTransition
                    {
                        Type = "Fade",
                        Duration = 250,
                    },
                },
            ],
        };

        PresentationModelUtilities.NormalizeSlide(slide, slideSize: null);

        Assert.ContainsSingle(slide.MediaCues);
        Assert.AreEqual("Walk In", slide.MediaCues[0].DisplayName);
        Assert.IsNotNull(slide.MediaCues[0].Transition);
        Assert.AreEqual("fade", slide.MediaCues[0].Transition!.Type);
        Assert.AreEqual(250, slide.MediaCues[0].Transition!.Duration);
    }

    [TestMethod]
    public void GetObjectShadows_reads_legacy_shadow_without_creating_shadows_array()
    {
        var layer = new ShapeLayer
        {
            Shadow = new LayerShadowModel { Color = "#010101", Enabled = true },
        };

        Assert.AreEqual("#010101", Assert.ContainsSingle(PresentationModelUtilities.GetObjectShadows(layer)).Color);
        Assert.IsNull(layer.Shadows);
    }

    [TestMethod]
    public void EnsureObjectShadows_promotes_legacy_shadow_and_assigns_id_REQ_OBJ_014()
    {
        var layer = new ShapeLayer
        {
            Shadow = new LayerShadowModel { Color = "#010101", Enabled = true },
        };

        List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);

        Assert.ContainsSingle(shadows);
        Assert.IsFalse(string.IsNullOrWhiteSpace(shadows[0].Id));
        Assert.AreSame(shadows, layer.Shadows);
        Assert.AreSame(shadows[0], layer.Shadow);
    }
}