using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class EditorAlignmentMoreOptionsTests
{
    [Fact]
    public void Catalog_IsTidyThenDistributeVerticalThenHorizontal()
    {
        EditorAlignmentMoreOptions.Catalog.Should().HaveCount(3);
        EditorAlignmentMoreOptions.Catalog.Select(item => item.AutomationId).Should().Equal(
            EditorAlignmentMoreOptions.TidyUpAutomationId,
            EditorAlignmentMoreOptions.DistributeVerticalAutomationId,
            EditorAlignmentMoreOptions.DistributeHorizontalAutomationId);
        EditorAlignmentMoreOptions.Catalog.Select(item => item.Text).Should().Equal(
            "Tidy up",
            "Distribute vertical spacing",
            "Distribute horizontal spacing");
        EditorAlignmentMoreOptions.Catalog.Select(item => item.IconKind).Should().Equal(
            "AlignTidyUp",
            "Align2DistributeVertical",
            "Align2DistributeHorizontal");
        EditorAlignmentMoreOptions.Catalog.Select(item => item.KeyboardAcceleratorText).Should().Equal(
            "Ctrl+Alt+Shift+T",
            "Alt+Shift+V",
            "Alt+Shift+H");
        EditorAlignmentMoreOptions.Catalog[0].MinimumSelection.Should().Be(2);
        EditorAlignmentMoreOptions.Catalog[1].MinimumSelection.Should().Be(3);
        EditorAlignmentMoreOptions.Catalog[2].MinimumSelection.Should().Be(3);
    }

    [Theory]
    [InlineData(-8, true, 0, false, false, "AlignTidyUp")]
    [InlineData(0, true, 0, false, false, "AlignTidyUp")]
    [InlineData(1, true, 1, false, false, "AlignTidyUp")]
    [InlineData(2, true, 2, true, false, "AlignTidyUp")]
    [InlineData(3, true, 3, true, true, "AlignTidyUp")]
    [InlineData(4, true, 4, true, true, "AlignTidyUp")]
    [InlineData(12, true, 12, true, true, "AlignTidyUp")]
    [InlineData(3, false, 0, false, false, "AlignTidyUp")]
    [InlineData(0, false, 0, false, false, "AlignTidyUp")]
    public void Resolve_CoversSelectionCountAndMissingSlide(
        int alignableLayerCount,
        bool hasSlide,
        int expectedCount,
        bool tidyUp,
        bool distribute,
        string expectedIcon)
    {
        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(alignableLayerCount, hasSlide);

        state.AlignableLayerCount.Should().Be(expectedCount);
        state.TriggerIsEnabled.Should().BeTrue();
        state.TriggerIconKind.Should().Be(expectedIcon);
        state.CanTidyUp.Should().Be(tidyUp);
        state.CanDistribute.Should().Be(distribute);
        EditorAlignmentMoreOptions.CanTidyUp(expectedCount).Should().Be(tidyUp);
        EditorAlignmentMoreOptions.CanDistribute(expectedCount).Should().Be(distribute);
        EditorAlignmentMoreOptions.FirstAvailableIconKind(expectedCount).Should().Be(expectedIcon);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(8)]
    public void Resolve_AlwaysExposesThreeMenuItemsInCatalogOrder(int selectedLayerCount)
    {
        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(selectedLayerCount);

        state.Items.Should().HaveCount(3);
        state.Items.Select(item => item.AutomationId).Should().Equal(
            EditorAlignmentMoreOptions.Catalog.Select(item => item.AutomationId));
        state.Items.Select(item => item.Text).Should().Equal(
            EditorAlignmentMoreOptions.Catalog.Select(item => item.Text));
        state.Items.Select(item => item.IconKind).Should().Equal(
            EditorAlignmentMoreOptions.Catalog.Select(item => item.IconKind));
    }

    [Fact]
    public void Resolve_DistributeCommandsEnableAndDisableTogether()
    {
        for (int count = 0; count <= 6; count++)
        {
            EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(count);
            bool distV = Item(state, EditorAlignmentMoreOptions.DistributeVerticalAutomationId).IsEnabled;
            bool distH = Item(state, EditorAlignmentMoreOptions.DistributeHorizontalAutomationId).IsEnabled;

            distV.Should().Be(distH, "count {0}", count);
            distV.Should().Be(count >= 3, "count {0}", count);
        }
    }

    [Fact]
    public void TriggerIconKind_IsFirstEnabledCatalogItemOrTidyFallback()
    {
        for (int count = -2; count <= 6; count++)
        {
            EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(count);
            EditorAlignmentMoreMenuItem? firstEnabled = state.Items.FirstOrDefault(item => item.IsEnabled);

            state.TriggerIconKind.Should().Be(
                firstEnabled?.IconKind ?? EditorAlignmentMoreOptions.TidyUpIconKind,
                "count {0}",
                count);
        }
    }

    [Fact]
    public void AlignAccelerators_AreAllDistinctTextAndPerDirection()
    {
        EditorAlignmentMoreOptions.AlignLeftAcceleratorText.Should().Be("Alt+Shift+Left");
        EditorAlignmentMoreOptions.AlignCenterAcceleratorText.Should().Be("Alt+Shift+C");
        EditorAlignmentMoreOptions.AlignRightAcceleratorText.Should().Be("Alt+Shift+Right");
        EditorAlignmentMoreOptions.AlignTopAcceleratorText.Should().Be("Alt+Shift+Up");
        EditorAlignmentMoreOptions.AlignMiddleAcceleratorText.Should().Be("Alt+Shift+M");
        EditorAlignmentMoreOptions.AlignBottomAcceleratorText.Should().Be("Alt+Shift+Down");
    }

    [Fact]
    public void AlignAccelerators_DoNotCollideWithTidyOrDistributeAccelerators()
    {
        string[] align = EditorAlignmentMoreOptions.AlignAccelerators.Keys.ToArray();
        string[] reserved = [EditorAlignmentMoreOptions.TidyUpAcceleratorText, EditorAlignmentMoreOptions.DistributeVerticalAcceleratorText, EditorAlignmentMoreOptions.DistributeHorizontalAcceleratorText];

        align.Should().OnlyHaveUniqueItems();
        align.Should().NotContain(reserved);
    }

    [Fact]
    public void TidyThreshold_IsLowerThanDistribute_SoDistributeIconIsUnreachableWithCurrentOrder()
    {
        EditorAlignmentMoreOptions.TidyUpMinimumSelection.Should().BeLessThan(
            EditorAlignmentMoreOptions.DistributeMinimumSelection);

        for (int count = 0; count <= 8; count++)
            EditorAlignmentMoreOptions.FirstAvailableIconKind(count).Should().Be("AlignTidyUp");
    }

    [Fact]
    public void CollectAlignableGeometry_EmptyInputs_ReturnsEmpty()
    {
        EditorAlignmentMoreOptions.CollectAlignableGeometry(null, Array.Empty<SlideLayer>())
            .Should().BeEmpty();
        EditorAlignmentMoreOptions.CollectAlignableGeometry(["a"], null)
            .Should().BeEmpty();
        EditorAlignmentMoreOptions.CollectAlignableGeometry([], [Layer("a")])
            .Should().BeEmpty();
    }

    [Fact]
    public void CollectAlignableGeometry_SkipsMissingBlankAndDuplicateIds()
    {
        SlideLayer a = Layer("layer-a", 10, 20, 30, 40);
        SlideLayer b = Layer("layer-b", 50, 60, 70, 80);

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(
                ["", "LAYER-B", "missing", "layer-b", "layer-a", " "],
                [a, b]);

        geometry.Should().Equal(
            ("layer-b", 50, 60, 70, 80),
            ("layer-a", 10, 20, 30, 40));
    }

    [Fact]
    public void CollectAlignableGeometry_IncludesHiddenAndLockedLayers()
    {
        SlideLayer hidden = Layer("hidden", 1, 2, 3, 4);
        hidden.Visible = false;
        hidden.Locked = true;

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(["hidden"], [hidden]);

        geometry.Should().ContainSingle().Which.Should().Be(("hidden", 1, 2, 3, 4));
    }

    [Fact]
    public void CollectAlignableGeometry_SelectedCountCanBeLowerThanSelectedIds()
    {
        SlideLayer a = Layer("a", 0, 0, 10, 10);
        SlideLayer b = Layer("b", 20, 0, 10, 10);

        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> geometry =
            EditorAlignmentMoreOptions.CollectAlignableGeometry(
                ["a", "ghost", "b", "also-missing"],
                [a, b]);

        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(geometry.Count);

        geometry.Should().HaveCount(2);
        state.CanTidyUp.Should().BeTrue();
        state.CanDistribute.Should().BeFalse();
    }

    [Fact]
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

        state.CanTidyUp.Should().BeTrue();
        state.CanDistribute.Should().BeTrue();
        Item(state, EditorAlignmentMoreOptions.TidyUpAutomationId).IsEnabled.Should().BeTrue();
        Item(state, EditorAlignmentMoreOptions.DistributeVerticalAutomationId).IsEnabled.Should().BeTrue();
        Item(state, EditorAlignmentMoreOptions.DistributeHorizontalAutomationId).IsEnabled.Should().BeTrue();
    }

    [Fact]
    public void Resolve_WithoutSlide_DisablesCommandsEvenWhenCountLooksValid()
    {
        EditorAlignmentMoreState state = EditorAlignmentMoreOptions.Resolve(4, hasSlide: false);

        state.Items.Should().OnlyContain(item => !item.IsEnabled);
        state.TriggerIsEnabled.Should().BeTrue();
        state.TriggerIconKind.Should().Be(EditorAlignmentMoreOptions.TidyUpIconKind);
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
