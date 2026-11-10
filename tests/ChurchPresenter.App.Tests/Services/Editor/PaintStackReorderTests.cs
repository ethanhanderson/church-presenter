using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-design-authoring")]
public sealed class PaintStackReorderTests
{
    [Fact]
    public void TryApply_PermutesItems_AUTH_083()
    {
        List<string> items = ["A", "B", "C"];

        PaintStackReorder.TryApply(items, [1, 0, 2]).Should().BeTrue();

        items.Should().Equal("B", "A", "C");
    }

    [Fact]
    public void TryApply_RejectsIdentityAndInvalidMaps_AUTH_083()
    {
        List<string> items = ["A", "B"];

        PaintStackReorder.TryApply(items, [0, 1]).Should().BeFalse();
        items.Should().Equal("A", "B");

        PaintStackReorder.TryApply(items, [0]).Should().BeFalse();
        PaintStackReorder.TryApply(items, [0, 0]).Should().BeFalse();
        PaintStackReorder.TryApply(items, [2, 0]).Should().BeFalse();
        PaintStackReorder.TryApply(["A"], [0]).Should().BeFalse();
    }
}
