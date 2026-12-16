using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestClass]
public sealed class LayerZOrderTests
{
    [TestMethod]
    public void ToDocumentOrder_reverses_display_list()
    {
        Assert.AreSequenceEqual(new string[] { "back", "mid", "front" }, LayerZOrder.ToDocumentOrder(["front", "mid", "back"]));
    }

    [TestMethod]
    public void ToDisplayOrder_reverses_document_list()
    {
        Assert.AreSequenceEqual(new string[] { "front", "mid", "back" }, LayerZOrder.ToDisplayOrder(["back", "mid", "front"]));
    }

    [TestMethod]
    public void TryBringForward_moves_toward_front()
    {
        var ids = new List<string> { "back", "mid", "front" };

        Assert.IsTrue(LayerZOrder.TryBringForward(ids, "mid"));

        Assert.AreSequenceEqual(new string[] { "back", "front", "mid" }, ids);
    }

    [TestMethod]
    public void TryBringForward_noops_when_already_front()
    {
        var ids = new List<string> { "back", "front" };

        Assert.IsFalse(LayerZOrder.TryBringForward(ids, "front"));

        Assert.AreSequenceEqual(new string[] { "back", "front" }, ids);
    }

    [TestMethod]
    public void TrySendBackward_noops_when_already_back()
    {
        var ids = new List<string> { "back", "front" };

        Assert.IsFalse(LayerZOrder.TrySendBackward(ids, "back"));

        Assert.AreSequenceEqual(new string[] { "back", "front" }, ids);
    }

    [TestMethod]
    public void TryBringToFront_and_SendToBack_move_to_ends()
    {
        var ids = new List<string> { "a", "b", "c" };

        Assert.IsTrue(LayerZOrder.TryBringToFront(ids, "a"));
        Assert.AreSequenceEqual(new string[] { "b", "c", "a" }, ids);

        Assert.IsTrue(LayerZOrder.TrySendToBack(ids, "c"));
        Assert.AreSequenceEqual(new string[] { "c", "b", "a" }, ids);
    }

    [TestMethod]
    public void TryMoveToDocumentIndex_clamps_and_rejects_missing_ids()
    {
        var ids = new List<string> { "a", "b" };

        Assert.IsFalse(LayerZOrder.TryMoveToDocumentIndex(ids, "missing", 0));
        Assert.IsFalse(LayerZOrder.TryMoveToDocumentIndex(ids, "a", 0));
        Assert.IsTrue(LayerZOrder.TryMoveToDocumentIndex(ids, "a", 99));
        Assert.AreSequenceEqual(new string[] { "b", "a" }, ids);
    }

    [TestMethod]
    public void SequenceEqual_is_ordinal_ignore_case()
    {
        Assert.IsTrue(LayerZOrder.SequenceEqual(["A", "b"], ["a", "B"]));
        Assert.IsFalse(LayerZOrder.SequenceEqual(["a"], ["a", "b"]));
    }
}

[TestClass]
public sealed class EditorMutationServiceLayerReorderTests
{
    [TestMethod]
    [TestCategory("spec-architecture-editor")]
    public void ReorderLayers_REQ_EDT_004_commits_z_order_and_keeps_selection()
    {
        (EditorMutationService mutation, EditorSessionService session, PresentationSlide slide, TextLayer back, ShapeLayer front) = CreateSession();
        session.SetSelectedLayerIds([front.Id]);

        EditorMutationResult? result = mutation.ReorderLayers([front.Id, back.Id]);

        Assert.IsNotNull(result);
        Assert.IsTrue(result!.Changed);
        Assert.AreSequenceEqual(new string[] { front.Id, back.Id }, session.ActiveSlide!.Layers.Select(layer => layer.Id));
        Assert.AreSequenceEqual(new string[] { front.Id }, result.SelectedLayerIds);
        Assert.AreSequenceEqual(new string[] { front.Id }, session.SelectedLayerIds);
        Assert.IsTrue(session.IsDirty);
        Assert.AreNotSame(session.ActiveSlide, slide);
    }

    [TestMethod]
    [TestCategory("spec-architecture-editor")]
    public void CommitActiveSlideMutation_keeps_all_selected_layer_ids()
    {
        (EditorMutationService mutation, EditorSessionService session, _, TextLayer back, ShapeLayer front) = CreateSession();
        session.SetSelectedLayerIds([back.Id, front.Id]);

        EditorMutationResult? result = mutation.CommitActiveSlideMutation(slide =>
        {
            foreach (SlideLayer layer in slide.Layers)
                layer.Transform.X += 12;
        });

        Assert.IsNotNull(result);
        Assert.IsTrue(result!.Changed);
        Assert.AreSequenceEqual(new string[] { back.Id, front.Id }, result.SelectedLayerIds);
        Assert.AreSequenceEqual(new string[] { back.Id, front.Id }, session.SelectedLayerIds);
    }

    [TestMethod]
    public void ReorderLayers_same_order_is_unchanged()
    {
        (EditorMutationService mutation, EditorSessionService session, _, TextLayer back, ShapeLayer front) = CreateSession();

        EditorMutationResult? result = mutation.ReorderLayers([back.Id, front.Id]);

        Assert.IsNotNull(result);
        Assert.IsFalse(result!.Changed);
        Assert.IsFalse(session.IsDirty);
        Assert.AreSequenceEqual(new string[] { back.Id, front.Id }, session.ActiveSlide!.Layers.Select(layer => layer.Id));
    }

    [TestMethod]
    public void ReorderLayers_appends_layers_missing_from_the_payload()
    {
        (EditorMutationService mutation, EditorSessionService session, _, TextLayer back, ShapeLayer front) = CreateSession();

        EditorMutationResult? result = mutation.ReorderLayers([front.Id]);

        Assert.IsTrue(result!.Changed);
        Assert.AreSequenceEqual(new string[] { front.Id, back.Id }, session.ActiveSlide!.Layers.Select(layer => layer.Id));
    }

    [TestMethod]
    public void ReorderLayers_returns_null_without_a_session()
    {
        var mutation = new EditorMutationService(
            new FakePresentationCommitService(),
            new EditorSessionService(),
            NullLogger<EditorMutationService>.Instance);

        Assert.IsNull(mutation.ReorderLayers(["a"]));
    }

    private static (EditorMutationService Mutation, EditorSessionService Session, PresentationSlide Slide, TextLayer Back, ShapeLayer Front) CreateSession()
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
        session.Load(project, @"C:\tmp\layer-z-order.cpres", slide.Id);

        var mutation = new EditorMutationService(
            new FakePresentationCommitService(),
            session,
            NullLogger<EditorMutationService>.Instance);

        return (mutation, session, slide, back, front);
    }
}
