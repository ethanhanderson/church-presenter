using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

/// <summary>Multi-select and envelope geometry rules from the editor selection spec (REQ-SEL-016, -017, -032, -033, -051).</summary>
[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class EditorUnionGeometryTests
{
    private readonly EditorCanvasGeometryService _service = new();

    private static readonly IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> TwoSquares =
    [
        ("a", new EditorLayerTransform(0, 0, 100, 100, 0)),
        ("b", new EditorLayerTransform(200, 0, 100, 100, 0)),
    ];

    private static readonly LayerBounds TwoSquaresUnion = new() { X = 0, Y = 0, Width = 300, Height = 100 };

    [TestMethod]
    public void ApplyUnionScale_ScalesFromUnionOrigin_REQ_SEL_032()
    {
        var result = _service.ApplyUnionScale(TwoSquares, TwoSquaresUnion, EditorTransformHandle.BottomRight, 2, 1, fromCenter: false);

        Assert.AreSequenceEqual(new string[] { "a", "b" }, result.Select(entry => entry.LayerId));
        Assert.AreEqual(new EditorLayerTransform(0, 0, 200, 100, 0), result[0].Transform);
        Assert.AreEqual(new EditorLayerTransform(400, 0, 200, 100, 0), result[1].Transform);
    }

    [TestMethod]
    public void ApplyUnionScale_FromCenter_KeepsUnionCenter_REQ_SEL_032()
    {
        var result = _service.ApplyUnionScale(TwoSquares, TwoSquaresUnion, EditorTransformHandle.Right, 2, 1, fromCenter: true);

        double left = result.Min(entry => entry.Transform.X);
        double right = result.Max(entry => entry.Transform.X + entry.Transform.Width);
        Assert.AreEqual(150, ((left + right) / 2), 1e-9);
        Assert.AreEqual(600, (right - left), 1e-9);
    }

    [TestMethod]
    public void GetLayerBounds_At90deg_IsEnvelope_AC_SEL_017()
    {
        LayerBounds bounds = _service.GetLayerBounds(0, 0, 200, 100, 90);

        Assert.AreEqual(50, bounds.X, 1e-9);
        Assert.AreEqual(-50, bounds.Y, 1e-9);
        Assert.AreEqual(100, bounds.Width, 1e-9);
        Assert.AreEqual(200, bounds.Height, 1e-9);
    }

    [TestMethod]
    public void ApplyOrientedResize_ClampsAtMinSize_NoFlip_REQ_SEL_016()
    {
        var start = new EditorLayerTransform(0, 0, 100, 50, 0);

        EditorLayerTransform result = _service.ApplyOrientedResize(start, EditorTransformHandle.Right, -500, 0, maintainAspect: false, fromCenter: false);

        Assert.AreEqual<double>(8, result.Width);
        Assert.AreEqual(0, result.X, 1e-9);
        Assert.AreEqual<double>(50, result.Height);
        Assert.AreEqual<double>(0, result.RotationDegrees);
    }

    [TestMethod]
    [DataRow(10, 3, true, 10, 0)]
    [DataRow(2, -9, true, 0, -9)]
    [DataRow(2, -9, false, 2, -9)]
    public void ConstrainAxisMove_ShiftKeepsDominantAxis_REQ_SEL_051(double dx, double dy, bool shift, double expectedX, double expectedY)
    {
        Assert.AreEqual<(double DeltaX, double DeltaY)>((expectedX, expectedY), _service.ConstrainAxisMove(dx, dy, shift));
    }
}
