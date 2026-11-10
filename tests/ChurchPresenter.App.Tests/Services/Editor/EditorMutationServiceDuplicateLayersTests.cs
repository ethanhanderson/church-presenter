using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor-selection")]
public sealed class EditorMutationServiceDuplicateLayersTests
{
    [Fact]
    public void DuplicateSelectedLayers_OffsetsClonesAndSelectsThem_REQ_SEL_054()
    {
        (EditorMutationService mutation, EditorSessionService session, TextLayer back, ShapeLayer front) = CreateSession();
        session.SetSelectedLayerIds([back.Id, front.Id]);
        double backX = back.Transform.X;
        double backY = back.Transform.Y;
        double frontX = front.Transform.X;
        double frontY = front.Transform.Y;

        EditorMutationResult? result = mutation.DuplicateSelectedLayers([back.Id, front.Id], offsetX: 16, offsetY: 16);

        result.Should().NotBeNull();
        result!.Changed.Should().BeTrue();
        session.ActiveSlide!.Layers.Should().HaveCount(4);
        IReadOnlyList<string> cloneIds = result.SelectedLayerIds;
        cloneIds.Should().HaveCount(2);
        cloneIds.Should().NotContain(back.Id);
        cloneIds.Should().NotContain(front.Id);
        session.SelectedLayerIds.Should().Equal(cloneIds);

        SlideLayer firstClone = session.ActiveSlide.Layers.Single(layer => layer.Id == cloneIds[0]);
        SlideLayer secondClone = session.ActiveSlide.Layers.Single(layer => layer.Id == cloneIds[1]);
        firstClone.Transform.X.Should().Be(backX + 16);
        firstClone.Transform.Y.Should().Be(backY + 16);
        secondClone.Transform.X.Should().Be(frontX + 16);
        secondClone.Transform.Y.Should().Be(frontY + 16);
        session.ActiveSlide.Layers.Select(layer => layer.Id).Should().Equal(back.Id, front.Id, cloneIds[0], cloneIds[1]);
    }

    [Fact]
    public void DuplicateSelectedLayers_ZeroOffsetKeepsPosition_REQ_SEL_053()
    {
        (EditorMutationService mutation, EditorSessionService session, TextLayer back, _) = CreateSession();
        double startX = back.Transform.X;
        double startY = back.Transform.Y;

        EditorMutationResult? result = mutation.DuplicateSelectedLayers([back.Id], offsetX: 0, offsetY: 0);

        result.Should().NotBeNull();
        result!.Changed.Should().BeTrue();
        SlideLayer clone = session.ActiveSlide!.Layers.Single(layer => layer.Id == result.SelectedLayerIds[0]);
        clone.Transform.X.Should().Be(startX);
        clone.Transform.Y.Should().Be(startY);
        clone.Id.Should().NotBe(back.Id);
    }

    [Fact]
    public void DuplicateSelectedLayers_ReturnsNullWithoutSelection()
    {
        (EditorMutationService mutation, _, _, _) = CreateSession();

        mutation.DuplicateSelectedLayers([]).Should().BeNull();
    }

    private static (EditorMutationService Mutation, EditorSessionService Session, TextLayer Back, ShapeLayer Front) CreateSession()
    {
        TextLayer back = PresentationModelUtilities.CreateTextLayer("Back", name: "Back");
        ShapeLayer front = PresentationModelUtilities.CreateShapeLayer();
        front.Name = "Front";
        var slide = new PresentationSlide
        {
            Id = "slide-1",
            Layers = [back, front],
        };
        var project = new PresentationProject { Slides = [slide] };
        PresentationModelUtilities.ReconcileArrangement(project);

        var session = new EditorSessionService();
        session.Load(project, @"C:\tmp\layer-duplicate.cpres", slide.Id);

        var mutation = new EditorMutationService(
            new Mock<IPresentationCommitService>().Object,
            session,
            NullLogger<EditorMutationService>.Instance);

        return (mutation, session, back, front);
    }
}
