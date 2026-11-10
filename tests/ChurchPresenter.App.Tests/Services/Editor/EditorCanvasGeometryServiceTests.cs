using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class EditorCanvasGeometryServiceTests
{
    private readonly EditorCanvasGeometryService _service = new();

    private static (string LayerId, double X, double Y, double Width, double Height) Layer(
        string id,
        double x,
        double y,
        double width = 100,
        double height = 50) => (id, x, y, width, height);

    [Fact]
    public void AlignLayers_Empty_ReturnsEmpty()
    {
        var result = _service.AlignLayers([], EditorAlignKind.Left);

        result.Should().BeEmpty();
    }

    [Fact]
    public void AlignLayers_TwoLayersLeft_AlignsToUnionLeft()
    {
        var layers = new[] { Layer("a", 50, 10), Layer("b", 200, 80) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Left);

        result.Should().HaveCount(2);
        result.Should().Contain(r => r.LayerId == "a" && r.X == 50 && r.Y == 10);
        result.Should().Contain(r => r.LayerId == "b" && r.X == 50);
    }

    [Fact]
    public void AlignLayers_TwoLayersCenter_AlignsToUnionCenter()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 50), Layer("b", 300, 0, 100, 50) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Center);

        result.Should().OnlyContain(r => r.X == 150);
    }

    [Fact]
    public void AlignLayers_TwoLayersRight_AlignsToUnionRight()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 50), Layer("b", 50, 0, 100, 50) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Right);

        result.Should().Contain(r => r.LayerId == "a" && r.X == 50);
        result.Should().Contain(r => r.LayerId == "b" && r.X == 50);
    }

    [Fact]
    public void AlignLayers_TwoLayersTop_AlignsToUnionTop()
    {
        var layers = new[] { Layer("a", 0, 20), Layer("b", 100, 80) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Top);

        result.Should().Contain(r => r.LayerId == "a" && r.Y == 20);
        result.Should().Contain(r => r.LayerId == "b" && r.Y == 20);
    }

    [Fact]
    public void AlignLayers_TwoLayersMiddle_AlignsToUnionMiddle()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 40), Layer("b", 0, 100, 100, 40) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Middle);

        result.Should().OnlyContain(r => r.Y == 50);
    }

    [Fact]
    public void AlignLayers_TwoLayersBottom_AlignsToUnionBottom()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 40), Layer("b", 0, 50, 100, 40) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Bottom);

        result.Should().Contain(r => r.LayerId == "a" && r.Y == 50);
        result.Should().Contain(r => r.LayerId == "b" && r.Y == 50);
    }

    [Fact]
    public void AlignLayers_SingleLayerWithFrame_AlignsToFrame()
    {
        var layers = new[] { Layer("a", 300, 200, 100, 50) };
        var frame = new LayerBounds { X = 0, Y = 0, Width = 1920, Height = 1080 };

        var left = _service.AlignLayers(layers, EditorAlignKind.Left, frame);
        var center = _service.AlignLayers(layers, EditorAlignKind.Center, frame);
        var right = _service.AlignLayers(layers, EditorAlignKind.Right, frame);
        var top = _service.AlignLayers(layers, EditorAlignKind.Top, frame);
        var middle = _service.AlignLayers(layers, EditorAlignKind.Middle, frame);
        var bottom = _service.AlignLayers(layers, EditorAlignKind.Bottom, frame);

        left.Should().ContainSingle().Which.Should().Be(("a", 0, 200));
        center.Should().ContainSingle().Which.Should().Be(("a", 910, 200));
        right.Should().ContainSingle().Which.Should().Be(("a", 1820, 200));
        top.Should().ContainSingle().Which.Should().Be(("a", 300, 0));
        middle.Should().ContainSingle().Which.Should().Be(("a", 300, 515));
        bottom.Should().ContainSingle().Which.Should().Be(("a", 300, 1030));
    }

    [Fact]
    public void AlignLayers_SingleLayerWithoutFrame_ReturnsOriginalPosition()
    {
        var layers = new[] { Layer("a", 300, 200) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Left);

        result.Should().ContainSingle().Which.Should().Be(("a", 300, 200));
    }

    [Fact]
    public void DistributeLayers_Empty_ReturnsEmpty()
    {
        _service.DistributeLayers([], EditorDistributeKind.Horizontal).Should().BeEmpty();
        _service.DistributeLayers([], EditorDistributeKind.Vertical).Should().BeEmpty();
    }

    [Fact]
    public void DistributeLayers_LessThanThree_ReturnsOriginalPositions()
    {
        var one = new[] { Layer("a", 40, 80) };
        var two = new[] { Layer("a", 0, 0), Layer("b", 200, 0) };

        _service.DistributeLayers(one, EditorDistributeKind.Horizontal).Should().Equal(("a", 40, 80));
        _service.DistributeLayers(one, EditorDistributeKind.Vertical).Should().Equal(("a", 40, 80));
        _service.DistributeLayers(two, EditorDistributeKind.Horizontal).Should().Equal(("a", 0, 0), ("b", 200, 0));
        _service.DistributeLayers(two, EditorDistributeKind.Vertical).Should().Equal(("a", 0, 0), ("b", 200, 0));
    }

    [Fact]
    public void DistributeLayers_Horizontal_EqualizesGapsAndKeepsOutermostEdges()
    {
        var layers = new[]
        {
            Layer("left", 0, 0, 50, 50),
            Layer("mid", 150, 0, 50, 50),
            Layer("right", 350, 0, 50, 50),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);

        var left = result.Single(r => r.LayerId == "left");
        var mid = result.Single(r => r.LayerId == "mid");
        var right = result.Single(r => r.LayerId == "right");

        left.X.Should().Be(0);
        right.X.Should().Be(350);
        (mid.X - (left.X + 50)).Should().Be(right.X - (mid.X + 50));
    }

    [Fact]
    public void DistributeLayers_Vertical_EqualizesGapsAndKeepsOutermostEdges()
    {
        var layers = new[]
        {
            Layer("top", 0, 0, 50, 50),
            Layer("mid", 0, 150, 50, 50),
            Layer("bottom", 0, 350, 50, 50),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Vertical);

        var top = result.Single(r => r.LayerId == "top");
        var mid = result.Single(r => r.LayerId == "mid");
        var bottom = result.Single(r => r.LayerId == "bottom");

        top.Y.Should().Be(0);
        bottom.Y.Should().Be(350);
        (mid.Y - (top.Y + 50)).Should().Be(bottom.Y - (mid.Y + 50));
    }

    [Fact]
    public void DistributeLayers_Horizontal_DoesNotRequireVerticalOverlap()
    {
        var layers = new[]
        {
            Layer("a", 0, 0, 40, 20),
            Layer("b", 80, 60, 40, 20),
            Layer("c", 200, 120, 40, 20),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);

        result.Single(r => r.LayerId == "a").Y.Should().Be(0);
        result.Single(r => r.LayerId == "b").Y.Should().Be(60);
        result.Single(r => r.LayerId == "c").Y.Should().Be(120);
        result.Single(r => r.LayerId == "a").X.Should().Be(0);
        result.Single(r => r.LayerId == "c").X.Should().Be(200);
        var mid = result.Single(r => r.LayerId == "b");
        (mid.X - 40).Should().Be(200 - (mid.X + 40));
    }

    [Fact]
    public void TidyUpLayers_LessThanTwo_ReturnsOriginalPositions()
    {
        var layers = new[] { Layer("a", 100, 100) };

        var result = _service.TidyUpLayers(layers);

        result.Should().ContainSingle().Which.Should().Be(("a", 100, 100));
    }

    [Fact]
    public void TidyUpLayers_SingleRow_EqualizesHorizontalGapsAndAlignsTop()
    {
        var layers = new[]
        {
            Layer("a", 0, 10, 50, 40),
            Layer("b", 120, 30, 50, 40),
            Layer("c", 300, 5, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        result.Should().HaveCount(3);
        result.Should().OnlyContain(r => r.Y == 5);

        var ordered = result.OrderBy(r => r.X).ToList();
        ordered[0].X.Should().Be(0);
        ordered[2].X.Should().Be(300);
        (ordered[1].X - (ordered[0].X + 50)).Should().Be(ordered[2].X - (ordered[1].X + 50));
    }

    [Fact]
    public void TidyUpLayers_SingleColumn_EqualizesVerticalGapsAndAlignsLeft()
    {
        var layers = new[]
        {
            Layer("a", 10, 0, 40, 40),
            Layer("b", 30, 120, 40, 40),
            Layer("c", 8, 300, 40, 40),
        };

        var result = _service.TidyUpLayers(layers);

        result.Should().OnlyContain(r => r.X == 8);
        var ordered = result.OrderBy(r => r.Y).ToList();
        ordered[0].Y.Should().Be(0);
        ordered[2].Y.Should().Be(300);
        (ordered[1].Y - (ordered[0].Y + 40)).Should().Be(ordered[2].Y - (ordered[1].Y + 40));
    }

    [Fact]
    public void TidyUpLayers_TwoLayersInRow_AlignsTopAndKeepsExistingGap()
    {
        var layers = new[]
        {
            Layer("a", 0, 18, 50, 40),
            Layer("b", 120, 4, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        result.Should().HaveCount(2);
        result.Should().OnlyContain(r => r.Y == 4);
        result.Single(r => r.LayerId == "a").X.Should().Be(0);
        result.Single(r => r.LayerId == "b").X.Should().Be(120);
    }

    [Fact]
    public void TidyUpLayers_TwoLayersInColumn_AlignsLeftAndKeepsExistingGap()
    {
        var layers = new[]
        {
            Layer("a", 22, 0, 40, 40),
            Layer("b", 8, 120, 40, 40),
        };

        var result = _service.TidyUpLayers(layers);

        result.Should().OnlyContain(r => r.X == 8);
        result.Single(r => r.LayerId == "a").Y.Should().Be(0);
        result.Single(r => r.LayerId == "b").Y.Should().Be(120);
    }

    [Fact]
    public void TidyUpLayers_TwoDimensionalGrid_PacksFromTopLeftWithEqualGaps()
    {
        var layers = new[]
        {
            Layer("a", 0, 0, 40, 30),
            Layer("b", 80, 5, 40, 30),
            Layer("c", 10, 70, 40, 30),
            Layer("d", 90, 75, 40, 30),
        };

        var result = _service.TidyUpLayers(layers);

        var a = result.Single(r => r.LayerId == "a");
        var b = result.Single(r => r.LayerId == "b");
        var c = result.Single(r => r.LayerId == "c");
        var d = result.Single(r => r.LayerId == "d");

        a.X.Should().Be(0);
        a.Y.Should().Be(0);
        b.Y.Should().Be(0);
        c.Y.Should().BeGreaterThan(a.Y);
        d.Y.Should().Be(c.Y);
        (b.X - (a.X + 40)).Should().Be(d.X - (c.X + 40));
        (c.Y - (a.Y + 30)).Should().BeApproximately(d.Y - (b.Y + 30), 0.001);
    }

    [Fact]
    public void TidyUpLayers_Empty_ReturnsEmpty()
    {
        _service.TidyUpLayers([]).Should().BeEmpty();
    }

    [Fact]
    public void DistributeLayers_AlreadyEven_KeepsPositions()
    {
        var layers = new[]
        {
            Layer("left", 0, 10, 50, 40),
            Layer("mid", 100, 20, 50, 40),
            Layer("right", 200, 30, 50, 40),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);

        result.Single(r => r.LayerId == "left").Should().Be(("left", 0, 10));
        result.Single(r => r.LayerId == "mid").Should().Be(("mid", 100, 20));
        result.Single(r => r.LayerId == "right").Should().Be(("right", 200, 30));
    }

    [Fact]
    public void DistributeLayers_FourLayers_EqualizesGapsAndKeepsOutermostEdges()
    {
        var layers = new[]
        {
            Layer("a", 0, 0, 40, 20),
            Layer("b", 80, 0, 40, 20),
            Layer("c", 200, 0, 40, 20),
            Layer("d", 400, 0, 40, 20),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);
        var ordered = result.OrderBy(r => r.X).ToList();

        ordered[0].X.Should().Be(0);
        ordered[3].X.Should().BeApproximately(400, 0.001);
        double gap0 = ordered[1].X - (ordered[0].X + 40);
        double gap1 = ordered[2].X - (ordered[1].X + 40);
        double gap2 = ordered[3].X - (ordered[2].X + 40);
        gap0.Should().BeApproximately(gap1, 0.001);
        gap1.Should().BeApproximately(gap2, 0.001);
    }

    [Fact]
    public void DistributeLayers_IdenticalOrigins_DoesNotThrowAndStacksOnAxis()
    {
        var layers = new[]
        {
            Layer("a", 50, 80, 40, 20),
            Layer("b", 50, 80, 40, 20),
            Layer("c", 50, 80, 40, 20),
        };

        var horizontal = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);
        var vertical = _service.DistributeLayers(layers, EditorDistributeKind.Vertical);

        horizontal.Should().OnlyContain(r => r.X == 50 && r.Y == 80);
        vertical.Should().OnlyContain(r => r.X == 50 && r.Y == 80);
    }

    [Fact]
    public void TidyUpLayers_OverlappingPair_PacksFlushOnTheRow()
    {
        var layers = new[]
        {
            Layer("a", 0, 0, 50, 40),
            Layer("b", 20, 8, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        result.Should().OnlyContain(r => r.Y == 0);
        result.Single(r => r.LayerId == "a").X.Should().Be(0);
        result.Single(r => r.LayerId == "b").X.Should().Be(50);
    }

    [Fact]
    public void TidyUpLayers_AlreadyPackedRow_KeepsGaps()
    {
        var layers = new[]
        {
            Layer("a", 0, 12, 50, 40),
            Layer("b", 70, 12, 50, 40),
            Layer("c", 140, 12, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        result.Should().Equal(
            ("a", 0, 12),
            ("b", 70, 12),
            ("c", 140, 12));
    }

    [Fact]
    public void TidyUpLayers_TwoSeparatedLayers_PacksAsGridFromTopLeft()
    {
        var layers = new[]
        {
            Layer("a", 10, 20, 40, 30),
            Layer("b", 120, 90, 40, 30),
        };

        var result = _service.TidyUpLayers(layers);

        result.Single(r => r.LayerId == "a").Should().Be(("a", 10, 20));
        result.Single(r => r.LayerId == "b").Should().Be(("b", 10, 90));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public void MapPresentationBoundsToArtboardLocal_ScalesWithZoom_REQ_EDT_021(double zoom)
    {
        var transform = new EditorCanvasTransform
        {
            Zoom = zoom,
            ViewOffsetX = 10,
            ViewOffsetY = 20,
            SlideOriginX = 100,
            SlideOriginY = 50,
        };
        var presentation = new LayerBounds { X = 80, Y = 40, Width = 200, Height = 100 };

        LayerBounds artboard = _service.MapPresentationBoundsToArtboardLocal(presentation, transform);

        artboard.X.Should().BeApproximately(80 * zoom, 0.001);
        artboard.Y.Should().BeApproximately(40 * zoom, 0.001);
        artboard.Width.Should().BeApproximately(200 * zoom, 0.001);
        artboard.Height.Should().BeApproximately(100 * zoom, 0.001);
    }
}
