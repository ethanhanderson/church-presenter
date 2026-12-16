using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

/// <summary>Application-computed selection chrome (SEL §4.1, REQ-SEL-030, REQ-SEL-031).</summary>
[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class EditorSelectionChromeBuilderTests
{
    private static readonly IEditorCanvasGeometryService Geometry = new EditorCanvasGeometryService();

    [TestMethod]
    [Ignore("Gap C413: EditorSelectionChromeBuilder is a stub")]
    public void Multi_select_gives_per_object_outlines_and_one_union_handle_set_REQ_SEL_031()
    {
        EditorSelectionChromeModel model = EditorSelectionChromeBuilder.Build(
            [
                new EditorChromeLayerInput("a", new EditorLayerTransform(0, 0, 100, 100, 0), false, false),
                new EditorChromeLayerInput("b", new EditorLayerTransform(200, 0, 100, 100, 45), false, false),
            ],
            new EditorCanvasTransform(),
            Geometry);

        Assert.AreEqual(EditorTransformHandleMode.MultiUnion, model.Mode);
        Assert.AreSequenceEqual(new string[] { "a", "b" }, model.PerObjectOutlines.Select(outline => outline.LayerId));
        Assert.HasCount(4, model.ActiveHandles!.ResizeHandles);
        Assert.IsNull(model.ActiveHandles.RotationHandle);
        Assert.IsFalse(model.HandlesDisabled);
    }

    [TestMethod]
    [Ignore("Gap C413: EditorSelectionChromeBuilder is a stub")]
    public void Empty_selection_gives_no_chrome()
    {
        EditorSelectionChromeModel model = EditorSelectionChromeBuilder.Build([], new EditorCanvasTransform(), Geometry);

        Assert.IsEmpty(model.PerObjectOutlines);
        Assert.IsNull(model.ActiveHandles);
        Assert.IsNull(model.DimensionBadge);
    }

    [TestMethod]
    public void Existing_handle_layout_has_four_corners_and_no_rotation_handle_REQ_SEL_030()
    {
        EditorHandleLayout layout = Geometry.ComputeHandleLayout(
            new EditorLayerTransform(0, 0, 100, 50, 30),
            new EditorCanvasTransform(),
            EditorTransformHandleMode.SingleObject,
            isLineShape: false);

        Assert.HasCount(4, layout.ResizeHandles);
        Assert.IsNull(layout.RotationHandle);
        Assert.IsNotNull(layout.DimensionBadge);
    }
}
