using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

/// <summary>Canvas selection rules that move into Application (REQ-SEL-021, -035, -036, -037; AUTH-023; I82).</summary>
[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class EditorCanvasSelectionPolicyTests
{
    [TestMethod]
    [Ignore("Gap C417: canvas selectability lives in EWVM.Canvas; Application policy is a stub")]
    public void LockedLayer_CanvasTransformRejected_HandlesDisabled_REQ_SEL_035()
    {
        ShapeLayer locked = PresentationModelUtilities.CreateShapeLayer();
        locked.Locked = true;

        Assert.IsFalse(EditorCanvasSelectionPolicy.IsCanvasSelectable(locked));
        Assert.IsTrue(EditorSelectionChromeBuilder.Build(
                [new EditorChromeLayerInput(locked.Id, new EditorLayerTransform(0, 0, 100, 100, 0), Locked: true, IsLineShape: false)],
                new EditorCanvasTransform(),
                new EditorCanvasGeometryService())
            .HandlesDisabled);
    }

    [TestMethod]
    [Ignore("Gap C417: canvas selectability lives in EWVM.Canvas; Application policy is a stub")]
    public void EditorHidden_layer_is_not_canvas_selectable_REQ_SEL_036()
    {
        ShapeLayer hidden = PresentationModelUtilities.CreateShapeLayer();
        hidden.EditorHidden = true;
        ShapeLayer normal = PresentationModelUtilities.CreateShapeLayer();

        Assert.IsFalse(EditorCanvasSelectionPolicy.IsCanvasSelectable(hidden));
        Assert.IsTrue(EditorCanvasSelectionPolicy.IsCanvasSelectable(normal));
    }

    [TestMethod]
    [Ignore("Gap C415: group deep-select is not built")]
    public void Group_first_click_selects_group_and_ctrl_click_selects_child_REQ_SEL_021()
    {
        ShapeLayer child = PresentationModelUtilities.CreateShapeLayer();
        var group = new GroupLayer { Id = "group-1", Name = "Group", ChildIds = [child.Id] };
        SlideLayer[] layers = [child, group];

        Assert.AreEqual("group-1", EditorCanvasSelectionPolicy.ResolveCanvasHit(layers, child.Id, ctrlHeld: false));
        Assert.AreEqual(child.Id, EditorCanvasSelectionPolicy.ResolveCanvasHit(layers, child.Id, ctrlHeld: true));
    }

    [TestMethod]
    [Ignore("Gap C416: line endpoint drag is not built")]
    public void Line_endpoint_drag_keeps_the_other_endpoint_and_min_length_REQ_SEL_037()
    {
        var start = new LineEndpoints(0, 0, 100, 0);

        LineEndpoints moved = EditorCanvasSelectionPolicy.MoveLineEndpoint(start, 1, -98, 0, snap15: false);

        Assert.AreEqual<(double X1, double Y1)>((0d, 0d), (moved.X1, moved.Y1));
        Assert.IsGreaterThanOrEqualTo(8, Math.Sqrt(Math.Pow(moved.X2 - moved.X1, 2) + Math.Pow(moved.Y2 - moved.Y1, 2)));
    }

    [TestMethod]
    [Ignore("Gap C418: Object List editorHidden toggle is not built")]
    public void Object_list_toggle_changes_only_editorHidden_AUTH_023()
    {
        ShapeLayer layer = PresentationModelUtilities.CreateShapeLayer();
        var slide = new PresentationSlide { Id = "s", Layers = [layer] };

        Assert.IsTrue(EditorCanvasSelectionPolicy.ToggleEditorHidden(slide, layer.Id));

        Assert.IsTrue(layer.EditorHidden);
        Assert.IsTrue(layer.Visible);
        Assert.IsFalse(EditorCanvasSelectionPolicy.ToggleEditorHidden(slide, "missing"));
    }
}
