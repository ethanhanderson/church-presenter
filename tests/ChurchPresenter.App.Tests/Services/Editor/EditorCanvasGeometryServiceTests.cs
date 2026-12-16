using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class EditorCanvasGeometryServiceTests
{
    private readonly EditorCanvasGeometryService _service = new();

    private static (string LayerId, double X, double Y, double Width, double Height) Layer(
        string id,
        double x,
        double y,
        double width = 100,
        double height = 50) => (id, x, y, width, height);

    [TestMethod]
    public void AlignLayers_Empty_ReturnsEmpty()
    {
        var result = _service.AlignLayers([], EditorAlignKind.Left);

        Assert.IsEmpty(result);
    }

    [TestMethod]
    public void AlignLayers_TwoLayersLeft_AlignsToUnionLeft()
    {
        var layers = new[] { Layer("a", 50, 10), Layer("b", 200, 80) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Left);

        Assert.HasCount(2, result);
        Assert.Contains(r => r.LayerId == "a" && r.X == 50 && r.Y == 10, result);
        Assert.Contains(r => r.LayerId == "b" && r.X == 50, result);
    }

    [TestMethod]
    public void AlignLayers_TwoLayersCenter_AlignsToUnionCenter()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 50), Layer("b", 300, 0, 100, 50) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Center);

        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.X == 150));
    }

    [TestMethod]
    public void AlignLayers_TwoLayersRight_AlignsToUnionRight()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 50), Layer("b", 50, 0, 100, 50) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Right);

        Assert.Contains(r => r.LayerId == "a" && r.X == 50, result);
        Assert.Contains(r => r.LayerId == "b" && r.X == 50, result);
    }

    [TestMethod]
    public void AlignLayers_TwoLayersTop_AlignsToUnionTop()
    {
        var layers = new[] { Layer("a", 0, 20), Layer("b", 100, 80) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Top);

        Assert.Contains(r => r.LayerId == "a" && r.Y == 20, result);
        Assert.Contains(r => r.LayerId == "b" && r.Y == 20, result);
    }

    [TestMethod]
    public void AlignLayers_TwoLayersMiddle_AlignsToUnionMiddle()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 40), Layer("b", 0, 100, 100, 40) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Middle);

        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.Y == 50));
    }

    [TestMethod]
    public void AlignLayers_TwoLayersBottom_AlignsToUnionBottom()
    {
        var layers = new[] { Layer("a", 0, 0, 100, 40), Layer("b", 0, 50, 100, 40) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Bottom);

        Assert.Contains(r => r.LayerId == "a" && r.Y == 50, result);
        Assert.Contains(r => r.LayerId == "b" && r.Y == 50, result);
    }

    [TestMethod]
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

        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 0, 200), Assert.ContainsSingle(left));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 910, 200), Assert.ContainsSingle(center));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 1820, 200), Assert.ContainsSingle(right));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 300, 0), Assert.ContainsSingle(top));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 300, 515), Assert.ContainsSingle(middle));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 300, 1030), Assert.ContainsSingle(bottom));
    }

    [TestMethod]
    public void AlignLayers_SingleLayerWithoutFrame_ReturnsOriginalPosition()
    {
        var layers = new[] { Layer("a", 300, 200) };

        var result = _service.AlignLayers(layers, EditorAlignKind.Left);

        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 300, 200), Assert.ContainsSingle(result));
    }

    [TestMethod]
    public void DistributeLayers_Empty_ReturnsEmpty()
    {
        Assert.IsEmpty(_service.DistributeLayers([], EditorDistributeKind.Horizontal));
        Assert.IsEmpty(_service.DistributeLayers([], EditorDistributeKind.Vertical));
    }

    [TestMethod]
    public void DistributeLayers_LessThanThree_ReturnsOriginalPositions()
    {
        var one = new[] { Layer("a", 40, 80) };
        var two = new[] { Layer("a", 0, 0), Layer("b", 200, 0) };

        Assert.AreSequenceEqual(new (string LayerId, double X, double Y)[] { ("a", 40, 80) }, _service.DistributeLayers(one, EditorDistributeKind.Horizontal));
        Assert.AreSequenceEqual(new (string LayerId, double X, double Y)[] { ("a", 40, 80) }, _service.DistributeLayers(one, EditorDistributeKind.Vertical));
        Assert.AreSequenceEqual(new (string LayerId, double X, double Y)[] { ("a", 0, 0), ("b", 200, 0) }, _service.DistributeLayers(two, EditorDistributeKind.Horizontal));
        Assert.AreSequenceEqual(new (string LayerId, double X, double Y)[] { ("a", 0, 0), ("b", 200, 0) }, _service.DistributeLayers(two, EditorDistributeKind.Vertical));
    }

    [TestMethod]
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

        Assert.AreEqual<double>(0, left.X);
        Assert.AreEqual<double>(350, right.X);
        Assert.AreEqual(right.X - (mid.X + 50), (mid.X - (left.X + 50)));
    }

    [TestMethod]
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

        Assert.AreEqual<double>(0, top.Y);
        Assert.AreEqual<double>(350, bottom.Y);
        Assert.AreEqual(bottom.Y - (mid.Y + 50), (mid.Y - (top.Y + 50)));
    }

    [TestMethod]
    public void DistributeLayers_Horizontal_DoesNotRequireVerticalOverlap()
    {
        var layers = new[]
        {
            Layer("a", 0, 0, 40, 20),
            Layer("b", 80, 60, 40, 20),
            Layer("c", 200, 120, 40, 20),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);

        Assert.AreEqual<double>(0, result.Single(r => r.LayerId == "a").Y);
        Assert.AreEqual<double>(60, result.Single(r => r.LayerId == "b").Y);
        Assert.AreEqual<double>(120, result.Single(r => r.LayerId == "c").Y);
        Assert.AreEqual<double>(0, result.Single(r => r.LayerId == "a").X);
        Assert.AreEqual<double>(200, result.Single(r => r.LayerId == "c").X);
        var mid = result.Single(r => r.LayerId == "b");
        Assert.AreEqual(200 - (mid.X + 40), (mid.X - 40));
    }

    [TestMethod]
    public void TidyUpLayers_LessThanTwo_ReturnsOriginalPositions()
    {
        var layers = new[] { Layer("a", 100, 100) };

        var result = _service.TidyUpLayers(layers);

        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 100, 100), Assert.ContainsSingle(result));
    }

    [TestMethod]
    public void TidyUpLayers_SingleRow_EqualizesHorizontalGapsAndAlignsTop()
    {
        var layers = new[]
        {
            Layer("a", 0, 10, 50, 40),
            Layer("b", 120, 30, 50, 40),
            Layer("c", 300, 5, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.HasCount(3, result);
        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.Y == 5));

        var ordered = result.OrderBy(r => r.X).ToList();
        Assert.AreEqual<double>(0, ordered[0].X);
        Assert.AreEqual<double>(300, ordered[2].X);
        Assert.AreEqual(ordered[2].X - (ordered[1].X + 50), (ordered[1].X - (ordered[0].X + 50)));
    }

    [TestMethod]
    public void TidyUpLayers_SingleColumn_EqualizesVerticalGapsAndAlignsLeft()
    {
        var layers = new[]
        {
            Layer("a", 10, 0, 40, 40),
            Layer("b", 30, 120, 40, 40),
            Layer("c", 8, 300, 40, 40),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.X == 8));
        var ordered = result.OrderBy(r => r.Y).ToList();
        Assert.AreEqual<double>(0, ordered[0].Y);
        Assert.AreEqual<double>(300, ordered[2].Y);
        Assert.AreEqual(ordered[2].Y - (ordered[1].Y + 40), (ordered[1].Y - (ordered[0].Y + 40)));
    }

    [TestMethod]
    public void TidyUpLayers_TwoLayersInRow_AlignsTopAndKeepsExistingGap()
    {
        var layers = new[]
        {
            Layer("a", 0, 18, 50, 40),
            Layer("b", 120, 4, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.HasCount(2, result);
        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.Y == 4));
        Assert.AreEqual<double>(0, result.Single(r => r.LayerId == "a").X);
        Assert.AreEqual<double>(120, result.Single(r => r.LayerId == "b").X);
    }

    [TestMethod]
    public void TidyUpLayers_TwoLayersInColumn_AlignsLeftAndKeepsExistingGap()
    {
        var layers = new[]
        {
            Layer("a", 22, 0, 40, 40),
            Layer("b", 8, 120, 40, 40),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.X == 8));
        Assert.AreEqual<double>(0, result.Single(r => r.LayerId == "a").Y);
        Assert.AreEqual<double>(120, result.Single(r => r.LayerId == "b").Y);
    }

    [TestMethod]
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

        Assert.AreEqual<double>(0, a.X);
        Assert.AreEqual<double>(0, a.Y);
        Assert.AreEqual<double>(0, b.Y);
        Assert.IsGreaterThan(a.Y, c.Y);
        Assert.AreEqual(c.Y, d.Y);
        Assert.AreEqual(d.X - (c.X + 40), (b.X - (a.X + 40)));
        Assert.AreEqual(d.Y - (b.Y + 30), (c.Y - (a.Y + 30)), 0.001);
    }

    [TestMethod]
    public void TidyUpLayers_Empty_ReturnsEmpty()
    {
        Assert.IsEmpty(_service.TidyUpLayers([]));
    }

    [TestMethod]
    public void DistributeLayers_AlreadyEven_KeepsPositions()
    {
        var layers = new[]
        {
            Layer("left", 0, 10, 50, 40),
            Layer("mid", 100, 20, 50, 40),
            Layer("right", 200, 30, 50, 40),
        };

        var result = _service.DistributeLayers(layers, EditorDistributeKind.Horizontal);

        Assert.AreEqual<(string LayerId, double X, double Y)>(("left", 0, 10), result.Single(r => r.LayerId == "left"));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("mid", 100, 20), result.Single(r => r.LayerId == "mid"));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("right", 200, 30), result.Single(r => r.LayerId == "right"));
    }

    [TestMethod]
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

        Assert.AreEqual<double>(0, ordered[0].X);
        Assert.AreEqual(400, ordered[3].X, 0.001);
        double gap0 = ordered[1].X - (ordered[0].X + 40);
        double gap1 = ordered[2].X - (ordered[1].X + 40);
        double gap2 = ordered[3].X - (ordered[2].X + 40);
        Assert.AreEqual(gap1, gap0, 0.001);
        Assert.AreEqual(gap2, gap1, 0.001);
    }

    [TestMethod]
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

        Assert.IsNotEmpty(horizontal);
        Assert.IsTrue(horizontal.All(r => r.X == 50 && r.Y == 80));
        Assert.IsNotEmpty(vertical);
        Assert.IsTrue(vertical.All(r => r.X == 50 && r.Y == 80));
    }

    [TestMethod]
    public void TidyUpLayers_OverlappingPair_PacksFlushOnTheRow()
    {
        var layers = new[]
        {
            Layer("a", 0, 0, 50, 40),
            Layer("b", 20, 8, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.IsNotEmpty(result);
        Assert.IsTrue(result.All(r => r.Y == 0));
        Assert.AreEqual<double>(0, result.Single(r => r.LayerId == "a").X);
        Assert.AreEqual<double>(50, result.Single(r => r.LayerId == "b").X);
    }

    [TestMethod]
    public void TidyUpLayers_AlreadyPackedRow_KeepsGaps()
    {
        var layers = new[]
        {
            Layer("a", 0, 12, 50, 40),
            Layer("b", 70, 12, 50, 40),
            Layer("c", 140, 12, 50, 40),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.AreSequenceEqual(new (string LayerId, double X, double Y)[] { ("a", 0, 12), ("b", 70, 12), ("c", 140, 12) }, result);
    }

    [TestMethod]
    public void TidyUpLayers_TwoSeparatedLayers_PacksAsGridFromTopLeft()
    {
        var layers = new[]
        {
            Layer("a", 10, 20, 40, 30),
            Layer("b", 120, 90, 40, 30),
        };

        var result = _service.TidyUpLayers(layers);

        Assert.AreEqual<(string LayerId, double X, double Y)>(("a", 10, 20), result.Single(r => r.LayerId == "a"));
        Assert.AreEqual<(string LayerId, double X, double Y)>(("b", 10, 90), result.Single(r => r.LayerId == "b"));
    }

    [TestMethod]
    [DataRow(0.5)]
    [DataRow(1.0)]
    [DataRow(2.0)]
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

        Assert.AreEqual(80 * zoom, artboard.X, 0.001);
        Assert.AreEqual(40 * zoom, artboard.Y, 0.001);
        Assert.AreEqual(200 * zoom, artboard.Width, 0.001);
        Assert.AreEqual(100 * zoom, artboard.Height, 0.001);
    }
}
