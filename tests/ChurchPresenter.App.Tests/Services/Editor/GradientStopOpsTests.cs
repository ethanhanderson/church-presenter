using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-design-authoring")]
public sealed class GradientStopOpsTests
{
    [Fact]
    public void ReversePositions_MirrorsEachStop_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#FFFFFF", Position = 0, Opacity = 1 },
            new() { Color = "#000000", Position = 100, Opacity = 0.36 },
        ];

        GradientStopOps.ReversePositions(stops);

        stops[0].Position.Should().Be(100);
        stops[1].Position.Should().Be(0);
        stops[1].Opacity.Should().Be(0.36);
    }

    [Fact]
    public void RotateAngle_AddsNinetyMod360_AUTH_083()
    {
        GradientStopOps.RotateAngle(90).Should().Be(180);
        GradientStopOps.RotateAngle(300).Should().Be(30);
        GradientStopOps.RotateAngle(null).Should().Be(180);
    }

    [Fact]
    public void TryRemoveAt_KeepsMinimumTwoStops_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#FFFFFF", Position = 0 },
            new() { Color = "#000000", Position = 100 },
        ];

        GradientStopOps.TryRemoveAt(stops, 0).Should().BeFalse();
        stops.Should().HaveCount(2);

        stops.Add(new GradientStop { Color = "#FF0000", Position = 50 });
        GradientStopOps.TryRemoveAt(stops, 1).Should().BeTrue();
        stops.Should().HaveCount(2);
    }

    [Fact]
    public void InsertAt_SamplesNeighborColorAndOpacity_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#000000", Position = 0, Opacity = 1 },
            new() { Color = "#FFFFFF", Position = 100, Opacity = 0 },
        ];

        int index = GradientStopOps.InsertAt(stops, 50, "#FF0000");

        index.Should().Be(1);
        stops.Should().HaveCount(3);
        stops[1].Position.Should().Be(50);
        stops[1].Color.Should().Be("#808080");
        stops[1].Opacity.Should().Be(0.5);
    }

    [Fact]
    public void LargestGapMidpoint_UsesWidestInterval_AUTH_083()
    {
        List<GradientStop> stops =
        [
            new() { Color = "#FFFFFF", Position = 0 },
            new() { Color = "#000000", Position = 20 },
        ];

        GradientStopOps.LargestGapMidpoint(stops).Should().Be(60);
    }
}
