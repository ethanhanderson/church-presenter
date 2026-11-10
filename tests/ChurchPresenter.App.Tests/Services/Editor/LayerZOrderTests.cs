using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace ChurchPresenter.App.Tests.Services.Editor;

public sealed class LayerZOrderTests
{
    [Fact]
    public void ToDocumentOrder_reverses_display_list()
    {
        LayerZOrder.ToDocumentOrder(["front", "mid", "back"])
            .Should().Equal("back", "mid", "front");
    }

    [Fact]
    public void ToDisplayOrder_reverses_document_list()
    {
        LayerZOrder.ToDisplayOrder(["back", "mid", "front"])
            .Should().Equal("front", "mid", "back");
    }

    [Fact]
    public void TryBringForward_moves_toward_front()
    {
        var ids = new List<string> { "back", "mid", "front" };

        LayerZOrder.TryBringForward(ids, "mid").Should().BeTrue();

        ids.Should().Equal("back", "front", "mid");
    }

    [Fact]
    public void TryBringForward_noops_when_already_front()
    {
        var ids = new List<string> { "back", "front" };

        LayerZOrder.TryBringForward(ids, "front").Should().BeFalse();

        ids.Should().Equal("back", "front");
    }

    [Fact]
    public void TrySendBackward_noops_when_already_back()
    {
        var ids = new List<string> { "back", "front" };

        LayerZOrder.TrySendBackward(ids, "back").Should().BeFalse();

        ids.Should().Equal("back", "front");
    }

    [Fact]
    public void TryBringToFront_and_SendToBack_move_to_ends()
    {
        var ids = new List<string> { "a", "b", "c" };

        LayerZOrder.TryBringToFront(ids, "a").Should().BeTrue();
        ids.Should().Equal("b", "c", "a");

        LayerZOrder.TrySendToBack(ids, "c").Should().BeTrue();
        ids.Should().Equal("c", "b", "a");
    }

    [Fact]
    public void TryMoveToDocumentIndex_clamps_and_rejects_missing_ids()
    {
        var ids = new List<string> { "a", "b" };

        LayerZOrder.TryMoveToDocumentIndex(ids, "missing", 0).Should().BeFalse();
        LayerZOrder.TryMoveToDocumentIndex(ids, "a", 0).Should().BeFalse();
        LayerZOrder.TryMoveToDocumentIndex(ids, "a", 99).Should().BeTrue();
        ids.Should().Equal("b", "a");
    }

    [Fact]
    public void SequenceEqual_is_ordinal_ignore_case()
    {
        LayerZOrder.SequenceEqual(["A", "b"], ["a", "B"]).Should().BeTrue();
        LayerZOrder.SequenceEqual(["a"], ["a", "b"]).Should().BeFalse();
    }
}

public sealed class EditorMutationServiceLayerReorderTests
{
    [Fact]
    [Trait("Spec", "spec-architecture-editor")]
    public void ReorderLayers_REQ_EDT_004_commits_z_order_and_keeps_selection()
    {
        (EditorMutationService mutation, EditorSessionService session, PresentationSlide slide, TextLayer back, ShapeLayer front) = CreateSession();
        session.SetSelectedLayerIds([front.Id]);

        EditorMutationResult? result = mutation.ReorderLayers([front.Id, back.Id]);

        result.Should().NotBeNull();
        result!.Changed.Should().BeTrue();
        session.ActiveSlide!.Layers.Select(layer => layer.Id).Should().Equal(front.Id, back.Id);
        result.SelectedLayerIds.Should().Equal(front.Id);
        session.SelectedLayerIds.Should().Equal(front.Id);
        session.IsDirty.Should().BeTrue();
        slide.Should().NotBeSameAs(session.ActiveSlide);
    }

    [Fact]
    [Trait("Spec", "spec-architecture-editor")]
    public void CommitActiveSlideMutation_keeps_all_selected_layer_ids()
    {
        (EditorMutationService mutation, EditorSessionService session, _, TextLayer back, ShapeLayer front) = CreateSession();
        session.SetSelectedLayerIds([back.Id, front.Id]);

        EditorMutationResult? result = mutation.CommitActiveSlideMutation(slide =>
        {
            foreach (SlideLayer layer in slide.Layers)
                layer.Transform.X += 12;
        });

        result.Should().NotBeNull();
        result!.Changed.Should().BeTrue();
        result.SelectedLayerIds.Should().Equal(back.Id, front.Id);
        session.SelectedLayerIds.Should().Equal(back.Id, front.Id);
    }

    [Fact]
    public void ReorderLayers_same_order_is_unchanged()
    {
        (EditorMutationService mutation, EditorSessionService session, _, TextLayer back, ShapeLayer front) = CreateSession();

        EditorMutationResult? result = mutation.ReorderLayers([back.Id, front.Id]);

        result.Should().NotBeNull();
        result!.Changed.Should().BeFalse();
        session.IsDirty.Should().BeFalse();
        session.ActiveSlide!.Layers.Select(layer => layer.Id).Should().Equal(back.Id, front.Id);
    }

    [Fact]
    public void ReorderLayers_appends_layers_missing_from_the_payload()
    {
        (EditorMutationService mutation, EditorSessionService session, _, TextLayer back, ShapeLayer front) = CreateSession();

        EditorMutationResult? result = mutation.ReorderLayers([front.Id]);

        result!.Changed.Should().BeTrue();
        session.ActiveSlide!.Layers.Select(layer => layer.Id).Should().Equal(front.Id, back.Id);
    }

    [Fact]
    public void ReorderLayers_returns_null_without_a_session()
    {
        var mutation = new EditorMutationService(
            new Mock<IPresentationCommitService>().Object,
            new EditorSessionService(),
            NullLogger<EditorMutationService>.Instance);

        mutation.ReorderLayers(["a"]).Should().BeNull();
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
            new Mock<IPresentationCommitService>().Object,
            session,
            NullLogger<EditorMutationService>.Instance);

        return (mutation, session, slide, back, front);
    }
}
