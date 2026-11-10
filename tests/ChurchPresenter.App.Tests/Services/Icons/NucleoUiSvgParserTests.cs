using System.Numerics;

using ChurchPresenter.Services.Icons;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Icons;

[Trait("Spec", "spec-architecture-editor")]
public sealed class NucleoUiSvgParserTests
{
    [Fact]
    public void Parse_AlignLeft_ReadsViewBoxLineAndTransformedRects()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-left.svg"));

        document.ViewBoxWidth.Should().Be(18);
        document.ViewBoxHeight.Should().Be(18);
        document.Primitives.Should().HaveCount(3);
        document.Primitives[0].Kind.Should().Be(NucleoUiSvgPrimitiveKind.Line);
        document.Primitives[0].IsSecondary.Should().BeTrue();
        document.Primitives[0].HasStroke.Should().BeTrue();
        document.Primitives[0].HasFill.Should().BeFalse();
        document.Primitives[0].X1.Should().Be(2.75f);
        document.Primitives[1].Kind.Should().Be(NucleoUiSvgPrimitiveKind.Rect);
        document.Primitives[1].RadiusX.Should().Be(1);
        document.Primitives[1].Transform.Should().NotBe(Matrix3x2.Identity);
        document.Primitives[2].Kind.Should().Be(NucleoUiSvgPrimitiveKind.Rect);
    }

    [Fact]
    public void Parse_DistributeIcons_ReadGuideLinesAndRoundedRect()
    {
        NucleoUiSvgDocument vertical = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-2-distribute-vertical.svg"));
        NucleoUiSvgDocument horizontal = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-2-distribute-horizontal.svg"));

        vertical.Primitives.Select(p => p.Kind).Should().Equal(
            NucleoUiSvgPrimitiveKind.Rect,
            NucleoUiSvgPrimitiveKind.Line,
            NucleoUiSvgPrimitiveKind.Line);
        horizontal.Primitives.Select(p => p.Kind).Should().Equal(
            NucleoUiSvgPrimitiveKind.Rect,
            NucleoUiSvgPrimitiveKind.Line,
            NucleoUiSvgPrimitiveKind.Line);
        vertical.Primitives.Should().OnlyContain(p => p.HasStroke && !p.HasFill);
        horizontal.Primitives.Should().OnlyContain(p => p.HasStroke && !p.HasFill);
        vertical.Primitives[0].Transform.Should().NotBe(Matrix3x2.Identity);
        horizontal.Primitives[0].Transform.Should().Be(Matrix3x2.Identity);
    }

    [Fact]
    public void Parse_AlignTidyUp_ReadsThreeClosedPaths()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("align-tidy-up.svg"));

        document.Primitives.Should().HaveCount(3);
        document.Primitives.Should().OnlyContain(p => p.Kind == NucleoUiSvgPrimitiveKind.Path);
        document.Primitives[0].IsSecondary.Should().BeTrue();
        document.Primitives[1].IsSecondary.Should().BeFalse();

        IReadOnlyList<NucleoUiSvgPathSegment> segments = NucleoUiSvgParser.ParsePath(document.Primitives[0].PathData);
        segments.Should().Contain(s => s.Op == NucleoUiSvgPathOp.Move);
        segments.Should().Contain(s => s.Op == NucleoUiSvgPathOp.Cubic);
        segments.Should().Contain(s => s.Op == NucleoUiSvgPathOp.Close);
    }

    [Fact]
    public void Parse_RotateObjClockwise_ReadsRectPathAndPolyline()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("rotate-obj-clockwise.svg"));

        document.Primitives.Select(p => p.Kind).Should().Equal(
            NucleoUiSvgPrimitiveKind.Rect,
            NucleoUiSvgPrimitiveKind.Path,
            NucleoUiSvgPrimitiveKind.Polyline);
        document.Primitives[0].RadiusX.Should().Be(1.5f);
        document.Primitives[2].Points.Should().HaveCount(3);
        document.Primitives[2].Points[0].Should().Be(new Vector2(6.25f, 1f));
    }

    [Fact]
    public void ParseTransform_TranslateThenRotate_RotatesAroundOriginThenTranslates()
    {
        Matrix3x2 matrix = NucleoUiSvgParser.ParseTransform("translate(16 -5) rotate(90)");

        Vector2 mapped = Vector2.Transform(new Vector2(1, 0), matrix);

        mapped.X.Should().BeApproximately(16, 0.001f);
        mapped.Y.Should().BeApproximately(-4, 0.001f);
    }

    [Fact]
    public void ParsePath_RelativeCubic_KeepsNucleoArcGeometry()
    {
        IReadOnlyList<NucleoUiSvgPathSegment> segments = NucleoUiSvgParser.ParsePath("M2.25,7.25c0-2.209,1.791-4,4-4h2.25");

        segments[0].Op.Should().Be(NucleoUiSvgPathOp.Move);
        segments[0].Values.Should().Equal(2.25f, 7.25f);
        segments[1].Op.Should().Be(NucleoUiSvgPathOp.Cubic);
        segments[1].Values[0].Should().BeApproximately(2.25f, 0.001f);
        segments[1].Values[1].Should().BeApproximately(5.041f, 0.001f);
        segments[1].Values[4].Should().BeApproximately(6.25f, 0.001f);
        segments[1].Values[5].Should().BeApproximately(3.25f, 0.001f);
        segments[2].Op.Should().Be(NucleoUiSvgPathOp.Line);
        segments[2].Values[0].Should().BeApproximately(8.5f, 0.001f);
    }

    [Fact]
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
            document.ViewBoxWidth.Should().Be(18, file);
            document.ViewBoxHeight.Should().Be(18, file);
            document.Primitives.Should().NotBeEmpty(file);
        }
    }

    [Fact]
    public void Parse_FlipHorizontal_ReadsFilledCirclesAndStrokedArrows()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("flip-horizontal.svg"));

        document.Primitives.Should().HaveCount(7);
        document.Primitives.Take(5).Should().OnlyContain(p =>
            p.Kind == NucleoUiSvgPrimitiveKind.Circle && p.HasFill && !p.HasStroke);
        document.Primitives.Skip(5).Should().OnlyContain(p =>
            p.Kind == NucleoUiSvgPrimitiveKind.Path && p.HasStroke && !p.HasFill);
        document.Primitives[0].X.Should().Be(9f);
        document.Primitives[0].Y.Should().Be(9f);
        document.Primitives[0].RadiusX.Should().Be(0.75f);
    }

    [Fact]
    public void Parse_Material2_ReadsSecondaryStripesAndRoundedRect()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("material-2.svg"));

        document.ViewBoxWidth.Should().Be(18);
        document.Primitives.Select(p => p.Kind).Should().Equal(
            NucleoUiSvgPrimitiveKind.Line,
            NucleoUiSvgPrimitiveKind.Line,
            NucleoUiSvgPrimitiveKind.Line,
            NucleoUiSvgPrimitiveKind.Rect);
        document.Primitives.Take(3).Should().OnlyContain(p => p.IsSecondary && p.HasStroke && !p.HasFill);
        document.Primitives[3].RadiusX.Should().Be(2);
        document.Primitives[3].HasStroke.Should().BeTrue();
        document.Primitives[3].HasFill.Should().BeFalse();
    }

    [Fact]
    public void Parse_AspectRatioSquare_ReadsRoundedRectAndCornerPolylines()
    {
        NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(ReadNucleoSvg("aspect-ratio-square.svg"));

        document.Primitives.Select(p => p.Kind).Should().Equal(
            NucleoUiSvgPrimitiveKind.Rect,
            NucleoUiSvgPrimitiveKind.Polyline,
            NucleoUiSvgPrimitiveKind.Polyline);
        document.Primitives.Should().OnlyContain(p => p.HasStroke && !p.HasFill);
        document.Primitives[0].RadiusX.Should().Be(2);
        document.Primitives[1].IsSecondary.Should().BeTrue();
        document.Primitives[1].Points.Should().HaveCount(3);
        document.Primitives[2].Points.Should().HaveCount(3);
    }

    [Fact]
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
            document.ViewBoxWidth.Should().Be(18, file);
            document.ViewBoxHeight.Should().Be(18, file);
            document.Primitives.Should().NotBeEmpty(file);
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
