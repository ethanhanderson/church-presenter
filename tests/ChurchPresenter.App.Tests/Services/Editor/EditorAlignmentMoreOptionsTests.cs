using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class EditorAlignmentMoreOptionsTests
{
    [TestMethod]
    [DataRow(-8, true, 0, false, false, "AlignTidyUp")]
    [DataRow(0, true, 0, false, false, "AlignTidyUp")]
    [DataRow(1, true, 1, false, false, "AlignTidyUp")]
    [DataRow(2, true, 2, true, false, "AlignTidyUp")]
    [DataRow(3, true, 3, true, true, "AlignTidyUp")]
    [DataRow(4, true, 4, true, true, "AlignTidyUp")]
    [DataRow(12, true, 12, true, true, "AlignTidyUp")]
    [DataRow(3, false, 0, false, false, "AlignTidyUp")]
    [DataRow(0, false, 0, false, false, "AlignTidyUp")]
    public void Resolve_CoversSelectionCountAndMissingSlide(
        int alignableLayerCount,
        bool hasSlide,
        int expectedCount,
        bool tidyUp,
        bool distribute,
        string expectedIcon)
    {
        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(alignableLayerCount, hasSlide);

        Assert.AreEqual(expectedCount, state.AlignableLayerCount);
        Assert.IsTrue(state.TriggerIsEnabled);
        Assert.AreEqual(expectedIcon, state.TriggerIconKind);
        Assert.AreEqual(tidyUp, state.CanTidyUp);
        Assert.AreEqual(distribute, state.CanDistribute);
        Assert.AreEqual(tidyUp, EditorAlignmentMoreOptions.CanTidyUp(expectedCount));
        Assert.AreEqual(distribute, EditorAlignmentMoreOptions.CanDistribute(expectedCount));
        Assert.AreEqual(expectedIcon, EditorAlignmentMoreOptions.FirstAvailableIconKind(expectedCount));
    }

    [TestMethod]
    public void Resolve_DistributeCommandsEnableAndDisableTogether()
    {
        for (int count = 0; count <= 6; count++)
        {
            EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(count);
            bool distV = Item(state, EditorAlignmentMoreOptions.DistributeVerticalAutomationId).IsEnabled;
            bool distH = Item(state, EditorAlignmentMoreOptions.DistributeHorizontalAutomationId).IsEnabled;

            Assert.AreEqual(distH, distV, string.Format("count {0}", count));
            Assert.AreEqual(count >= 3, distV, string.Format("count {0}", count));
        }
    }

    [TestMethod]
    public void AlignAccelerators_DoNotCollideWithTidyOrDistributeAccelerators()
    {
        string[] align = EditorAlignmentMoreOptions.AlignAccelerators.Keys.ToArray();
        string[] reserved = [EditorAlignmentMoreOptions.TidyUpAcceleratorText, EditorAlignmentMoreOptions.DistributeVerticalAcceleratorText, EditorAlignmentMoreOptions.DistributeHorizontalAcceleratorText];

        Assert.AreAllDistinct(align);
        Assert.IsEmpty(align.Intersect(reserved));
    }

    [TestMethod]
    public void CollectAlignableGeometry_EmptyInputs_ReturnsEmpty()
    {
        Assert.IsEmpty(EditorAlignmentMoreOptions.CollectAlignableGeometry(null, Array.Empty<SlideLayer>()));
        Assert.IsEmpty(EditorAlignmentMoreOptions.CollectAlignableGeometry(["a"], null));
        Assert.IsEmpty(EditorAlignmentMoreOptions.CollectAlignableGeometry([], [Layer("a")]));
    }

    [TestMethod]
    public void CollectAlignableGeometry_SkipsMissingBlankAndDuplicateIds()
    {
        SlideLayer a = Layer("layer-a", 10, 20, 30, 40);
        SlideLayer b = Layer("layer-b", 50, 60, 70, 80);

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(
                ["", "LAYER-B", "missing", "layer-b", "layer-a", " "],
                [a, b]);

        Assert.AreSequenceEqual(new (string LayerId, double X, double Y, double Width, double Height)[] { ("layer-b", 50, 60, 70, 80), ("layer-a", 10, 20, 30, 40) }, geometry);
    }

    [TestMethod]
    public void CollectAlignableGeometry_IncludesHiddenAndLockedLayers()
    {
        SlideLayer hidden = Layer("hidden", 1, 2, 3, 4);
        hidden.Visible = false;
        hidden.Locked = true;

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(["hidden"], [hidden]);

        Assert.AreEqual<(string LayerId, double X, double Y, double Width, double Height)>(("hidden", 1, 2, 3, 4), Assert.ContainsSingle(geometry));
    }

    [TestMethod]
    public void CollectAlignableGeometry_SelectedCountCanBeLowerThanSelectedIds()
    {
        SlideLayer a = Layer("a", 0, 0, 10, 10);
        SlideLayer b = Layer("b", 20, 0, 10, 10);

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(
                ["a", "ghost", "b", "also-missing"],
                [a, b]);

        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(geometry.Count);

        Assert.HasCount(2, geometry);
        Assert.IsTrue(state.CanTidyUp);
        Assert.IsFalse(state.CanDistribute);
    }

    [TestMethod]
    public void CollectAlignableGeometry_ThreeMatchingLayers_EnablesDistribute()
    {
        var layers = new SlideLayer[]
        {
            Layer("a"),
            Layer("b"),
            Layer("c"),
        };

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(["a", "b", "c"], layers);

        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(geometry.Count, hasSlide: true);

        Assert.IsTrue(state.CanTidyUp);
        Assert.IsTrue(state.CanDistribute);
        Assert.IsTrue(Item(state, EditorAlignmentMoreOptions.TidyUpAutomationId).IsEnabled);
        Assert.IsTrue(Item(state, EditorAlignmentMoreOptions.DistributeVerticalAutomationId).IsEnabled);
        Assert.IsTrue(Item(state, EditorAlignmentMoreOptions.DistributeHorizontalAutomationId).IsEnabled);
    }

    [TestMethod]
    public void Resolve_WithoutSlide_DisablesCommandsEvenWhenCountLooksValid()
    {
        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(4, hasSlide: false);

        Assert.IsNotEmpty(state.Items);
        Assert.IsTrue(state.Items.All(item => !item.IsEnabled));
        Assert.IsTrue(state.TriggerIsEnabled);
        Assert.AreEqual(EditorAlignmentMoreOptions.TidyUpIconKind, state.TriggerIconKind);
    }

    private static EditorAlignmentMoreMenuItem Item(EditorAlignmentMoreState state, string automationId) =>
        state.Items.Single(item => item.AutomationId == automationId);

    private static ShapeLayer Layer(
        string id,
        double x = 0,
        double y = 0,
        double width = 100,
        double height = 50) =>
        new()
        {
            Id = id,
            Transform = new LayerTransformModel
            {
                X = x,
                Y = y,
                Width = width,
                Height = height,
            },
        };
}
