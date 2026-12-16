using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class EditorMutationServiceDuplicateLayersTests
{
    [TestMethod]
    public void DuplicateSelectedLayers_OffsetsClonesAndSelectsThem_REQ_SEL_054()
    {
        (EditorMutationService mutation, EditorSessionService session, TextLayer back, ShapeLayer front) = CreateSession();
        session.SetSelectedLayerIds([back.Id, front.Id]);
        double backX = back.Transform.X;
        double backY = back.Transform.Y;
        double frontX = front.Transform.X;
        double frontY = front.Transform.Y;

        EditorMutationResult? result = mutation.DuplicateSelectedLayers([back.Id, front.Id], offsetX: 16, offsetY: 16);

        Assert.IsNotNull(result);
        Assert.IsTrue(result!.Changed);
        Assert.HasCount(4, session.ActiveSlide!.Layers);
        IReadOnlyList<string> cloneIds = result.SelectedLayerIds;
        Assert.HasCount(2, cloneIds);
        Assert.DoesNotContain(back.Id, cloneIds);
        Assert.DoesNotContain(front.Id, cloneIds);
        Assert.AreSequenceEqual(cloneIds, session.SelectedLayerIds);

        SlideLayer firstClone = session.ActiveSlide.Layers.Single(layer => layer.Id == cloneIds[0]);
        SlideLayer secondClone = session.ActiveSlide.Layers.Single(layer => layer.Id == cloneIds[1]);
        Assert.AreEqual(backX + 16, firstClone.Transform.X);
        Assert.AreEqual(backY + 16, firstClone.Transform.Y);
        Assert.AreEqual(frontX + 16, secondClone.Transform.X);
        Assert.AreEqual(frontY + 16, secondClone.Transform.Y);
        Assert.AreSequenceEqual(new string[] { back.Id, front.Id, cloneIds[0], cloneIds[1] }, session.ActiveSlide.Layers.Select(layer => layer.Id));
    }

    [TestMethod]
    public void DuplicateSelectedLayers_ZeroOffsetKeepsPosition_REQ_SEL_053()
    {
        (EditorMutationService mutation, EditorSessionService session, TextLayer back, _) = CreateSession();
        double startX = back.Transform.X;
        double startY = back.Transform.Y;

        EditorMutationResult? result = mutation.DuplicateSelectedLayers([back.Id], offsetX: 0, offsetY: 0);

        Assert.IsNotNull(result);
        Assert.IsTrue(result!.Changed);
        SlideLayer clone = session.ActiveSlide!.Layers.Single(layer => layer.Id == result.SelectedLayerIds[0]);
        Assert.AreEqual(startX, clone.Transform.X);
        Assert.AreEqual(startY, clone.Transform.Y);
        Assert.AreNotEqual(back.Id, clone.Id);
    }

    [TestMethod]
    public void DuplicateSelectedLayers_ReturnsNullWithoutSelection()
    {
        (EditorMutationService mutation, _, _, _) = CreateSession();

        Assert.IsNull(mutation.DuplicateSelectedLayers([]));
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
            new FakePresentationCommitService(),
            session,
            NullLogger<EditorMutationService>.Instance);

        return (mutation, session, back, front);
    }
}
