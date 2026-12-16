using System.Numerics;

using ChurchPresenter.Services.Icons;

namespace ChurchPresenter.App.Tests.Services.Icons;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class NucleoUiSvgParserTests
{
    [TestMethod]
    public void Parse_AlignLeft_ReadsViewBoxLineAndTransformedRects()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-left.svg"));

        Assert.AreEqual<float>(18, document.ViewBoxWidth);
        Assert.AreEqual<float>(18, document.ViewBoxHeight);
        Assert.HasCount(3, document.Primitives);
        Assert.AreEqual(NucleoUiSvgPrimitiveKind.Line, document.Primitives[0].Kind);
        Assert.IsTrue(document.Primitives[0].IsSecondary);
        Assert.IsTrue(document.Primitives[0].HasStroke);
        Assert.IsFalse(document.Primitives[0].HasFill);
        Assert.AreEqual(2.75f, document.Primitives[0].X1);
        Assert.AreEqual(NucleoUiSvgPrimitiveKind.Rect, document.Primitives[1].Kind);
        Assert.AreEqual<float>(1, document.Primitives[1].RadiusX);
        Assert.AreNotEqual(Matrix3x2.Identity, document.Primitives[1].Transform);
        Assert.AreEqual(NucleoUiSvgPrimitiveKind.Rect, document.Primitives[2].Kind);
    }

    [TestMethod]
    public void Parse_Star_ReadsThePolygonAsAClosedStrokedPolyline()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("star.svg"));

        NucleoUiSvgPrimitive star = document.Primitives.Single();
        Assert.AreEqual(NucleoUiSvgPrimitiveKind.Polyline, star.Kind);
        Assert.IsTrue(star.HasStroke);
        Assert.IsFalse(star.HasFill);
        Assert.HasCount(11, star.Points);
        Assert.AreEqual(star.Points[0], star.Points[^1], "the outline returns to its first point");

        NucleoUiSvgPrimitive open = NucleoUiSvgParser.Parse(
            "<svg viewBox=\"0 0 18 18\"><polygon points=\"1 1 9 1 9 9\" fill=\"none\" stroke=\"currentColor\"/></svg>").Primitives.Single();
        Assert.HasCount(4, open.Points, "a polygon that does not repeat its first point is closed");
        Assert.AreEqual(new Vector2(1, 1), open.Points[^1]);
    }

    [TestMethod]
    public void Parse_DistributeIcons_ReadGuideLinesAndRoundedRect()
    {
        NucleoUiSvgDocument vertical = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-2-distribute-vertical.svg"));
        NucleoUiSvgDocument horizontal = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-2-distribute-horizontal.svg"));

        Assert.AreSequenceEqual(new NucleoUiSvgPrimitiveKind[] { NucleoUiSvgPrimitiveKind.Rect, NucleoUiSvgPrimitiveKind.Line, NucleoUiSvgPrimitiveKind.Line }, vertical.Primitives.Select(p => p.Kind));
        Assert.AreSequenceEqual(new NucleoUiSvgPrimitiveKind[] { NucleoUiSvgPrimitiveKind.Rect, NucleoUiSvgPrimitiveKind.Line, NucleoUiSvgPrimitiveKind.Line }, horizontal.Primitives.Select(p => p.Kind));
        Assert.IsNotEmpty(vertical.Primitives);
        Assert.IsTrue(vertical.Primitives.All(p => p.HasStroke && !p.HasFill));
        Assert.IsNotEmpty(horizontal.Primitives);
        Assert.IsTrue(horizontal.Primitives.All(p => p.HasStroke && !p.HasFill));
        Assert.AreNotEqual(Matrix3x2.Identity, vertical.Primitives[0].Transform);
        Assert.AreEqual(Matrix3x2.Identity, horizontal.Primitives[0].Transform);
    }

    [TestMethod]
    public void Parse_AlignTidyUp_ReadsThreeClosedPaths()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-tidy-up.svg"));

        Assert.HasCount(3, document.Primitives);
        Assert.IsNotEmpty(document.Primitives);
        Assert.IsTrue(document.Primitives.All(p => p.Kind == NucleoUiSvgPrimitiveKind.Path));
        Assert.IsTrue(document.Primitives[0].IsSecondary);
        Assert.IsFalse(document.Primitives[1].IsSecondary);

        IReadOnlyList<NucleoUiSvgPathSegment> segments = NucleoUiSvgParser.ParsePath(document.Primitives[0].PathData);
        Assert.Contains(s => s.Op == NucleoUiSvgPathOp.Move, segments);
        Assert.Contains(s => s.Op == NucleoUiSvgPathOp.Cubic, segments);
        Assert.Contains(s => s.Op == NucleoUiSvgPathOp.Close, segments);
    }

    [TestMethod]
    public void Parse_RotateObjClockwise_ReadsRectPathAndPolyline()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("rotate-obj-clockwise.svg"));

        Assert.AreSequenceEqual(new NucleoUiSvgPrimitiveKind[] { NucleoUiSvgPrimitiveKind.Rect, NucleoUiSvgPrimitiveKind.Path, NucleoUiSvgPrimitiveKind.Polyline }, document.Primitives.Select(p => p.Kind));
        Assert.AreEqual(1.5f, document.Primitives[0].RadiusX);
        Assert.HasCount(3, document.Primitives[2].Points);
        Assert.AreEqual(new Vector2(6.25f, 1f), document.Primitives[2].Points[0]);
    }

    [TestMethod]
    public void ParseTransform_TranslateThenRotate_RotatesAroundOriginThenTranslates()
    {
        Matrix3x2 matrix = NucleoUiSvgParser.ParseTransform("translate(16 -5) rotate(90)");

        Vector2 mapped = Vector2.Transform(new Vector2(1, 0), matrix);

        Assert.AreEqual(16, mapped.X, 0.001f);
        Assert.AreEqual(-4, mapped.Y, 0.001f);
    }

    [TestMethod]
    public void ParsePath_RelativeCubic_KeepsNucleoArcGeometry()
    {
        IReadOnlyList<NucleoUiSvgPathSegment> segments = NucleoUiSvgParser.ParsePath("M2.25,7.25c0-2.209,1.791-4,4-4h2.25");

        Assert.AreEqual(NucleoUiSvgPathOp.Move, segments[0].Op);
        Assert.AreSequenceEqual(new float[] { 2.25f, 7.25f }, segments[0].Values);
        Assert.AreEqual(NucleoUiSvgPathOp.Cubic, segments[1].Op);
        Assert.AreEqual(2.25f, segments[1].Values[0], 0.001f);
        Assert.AreEqual(5.041f, segments[1].Values[1], 0.001f);
        Assert.AreEqual(6.25f, segments[1].Values[4], 0.001f);
        Assert.AreEqual(3.25f, segments[1].Values[5], 0.001f);
        Assert.AreEqual(NucleoUiSvgPathOp.Line, segments[2].Op);
        Assert.AreEqual(8.5f, segments[2].Values[0], 0.001f);
    }

    [TestMethod]
    public void Parse_AllPositionIcons_HaveGeometryInEighteenPixelViewBox()
    {
        string[] files =
        [
            "align-left.svg",
            "align-horizontal.svg",
            "align-right.svg",
            "align-top.svg",
            "align-vertical.svg",
            "align-bottom.svg",
            "align-tidy-up.svg",
            "align-2-distribute-vertical.svg",
            "align-2-distribute-horizontal.svg",
            "rotate-obj-clockwise.svg",
            "flip-horizontal.svg",
            "flip-vertical.svg",
            "aspect-ratio-square.svg",
        ];

        foreach (string file in files)
        {
            NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg(file));
            Assert.AreEqual<float>(18, document.ViewBoxWidth, file);
            Assert.AreEqual<float>(18, document.ViewBoxHeight, file);
            Assert.IsNotEmpty(document.Primitives, file);
        }
    }

    [TestMethod]
    public void Parse_FlipHorizontal_ReadsFilledCirclesAndStrokedArrows()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("flip-horizontal.svg"));

        Assert.HasCount(7, document.Primitives);
        Assert.IsNotEmpty(document.Primitives.Take(5));
        Assert.IsTrue(document.Primitives.Take(5).All(p =>
            p.Kind == NucleoUiSvgPrimitiveKind.Circle && p.HasFill && !p.HasStroke));
        Assert.IsNotEmpty(document.Primitives.Skip(5));
        Assert.IsTrue(document.Primitives.Skip(5).All(p =>
            p.Kind == NucleoUiSvgPrimitiveKind.Path && p.HasStroke && !p.HasFill));
        Assert.AreEqual(9f, document.Primitives[0].X);
        Assert.AreEqual(9f, document.Primitives[0].Y);
        Assert.AreEqual(0.75f, document.Primitives[0].RadiusX);
    }

    [TestMethod]
    public void Parse_Material2_ReadsSecondaryStripesAndRoundedRect()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("material-2.svg"));

        Assert.AreEqual<float>(18, document.ViewBoxWidth);
        Assert.AreSequenceEqual(new NucleoUiSvgPrimitiveKind[] { NucleoUiSvgPrimitiveKind.Line, NucleoUiSvgPrimitiveKind.Line, NucleoUiSvgPrimitiveKind.Line, NucleoUiSvgPrimitiveKind.Rect }, document.Primitives.Select(p => p.Kind));
        Assert.IsNotEmpty(document.Primitives.Take(3));
        Assert.IsTrue(document.Primitives.Take(3).All(p => p.IsSecondary && p.HasStroke && !p.HasFill));
        Assert.AreEqual<float>(2, document.Primitives[3].RadiusX);
        Assert.IsTrue(document.Primitives[3].HasStroke);
        Assert.IsFalse(document.Primitives[3].HasFill);
    }

    [TestMethod]
    public void Parse_AspectRatioSquare_ReadsRoundedRectAndCornerPolylines()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("aspect-ratio-square.svg"));

        Assert.AreSequenceEqual(new NucleoUiSvgPrimitiveKind[] { NucleoUiSvgPrimitiveKind.Rect, NucleoUiSvgPrimitiveKind.Polyline, NucleoUiSvgPrimitiveKind.Polyline }, document.Primitives.Select(p => p.Kind));
        Assert.IsNotEmpty(document.Primitives);
        Assert.IsTrue(document.Primitives.All(p => p.HasStroke && !p.HasFill));
        Assert.AreEqual<float>(2, document.Primitives[0].RadiusX);
        Assert.IsTrue(document.Primitives[1].IsSecondary);
        Assert.HasCount(3, document.Primitives[1].Points);
        Assert.HasCount(3, document.Primitives[2].Points);
    }

    [TestMethod]
    public void Parse_TypographyIcons_HaveGeometryInEighteenPixelViewBox()
    {
        string[] files =
        [
            "text-align-left.svg",
            "text-align-center.svg",
            "text-align-right.svg",
            "text-align-justify.svg",
            "line-height.svg",
            "letter-spacing.svg",
        ];

        foreach (string file in files)
        {
            NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg(file));
            Assert.AreEqual<float>(18, document.ViewBoxWidth, file);
            Assert.AreEqual<float>(18, document.ViewBoxHeight, file);
            Assert.IsNotEmpty(document.Primitives, file);
        }
    }

    private static string ReadNucleoSvg(string fileName)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "apps", "windows", "ChurchPresenter", "Assets", "Icons", "Nucleo", fileName);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Could not find Nucleo SVG '{fileName}' from the test output directory.");
    }
}
