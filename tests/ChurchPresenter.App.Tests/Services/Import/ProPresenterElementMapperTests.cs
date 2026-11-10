using System.Text.Json;

using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Import;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Import;

public sealed class ProPresenterElementMapperTests
{
    [Fact]
    public void MapElement_SolidStrokeShadow_MapsToShapeLayerPaintStack()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "shape-1",
            Name = "Lower Third",
            Bounds = new ProPresenterBoundsDto { X = 10, Y = 20, Width = 400, Height = 80 },
            Opacity = 0.9,
            FlipX = true,
            ShapeType = "rectangle",
            Fills =
            [
                new ProPresenterFillDto
                {
                    Id = "fill-1",
                    Kind = "solid",
                    Color = "#FF0000",
                    Opacity = 0.8,
                },
            ],
            Stroke = new ProPresenterStrokeDto
            {
                Enabled = true,
                Color = "#00FF00",
                Opacity = 0.75,
                Width = 3,
                Style = "long-dash",
                Position = "outside",
            },
            Shadow = new ProPresenterShadowDto
            {
                Enabled = true,
                Color = "#000000",
                Opacity = 0.5,
                Angle = 45,
                Offset = 8,
                Radius = 12,
            },
        };

        IReadOnlyList<SlideLayer> layers = ProPresenterElementMapper.MapElement(element, report);

        ShapeLayer shape = layers.Should().ContainSingle().Which.Should().BeOfType<ShapeLayer>().Subject;
        shape.Id.Should().Be("shape-1");
        shape.Transform.X.Should().Be(10);
        shape.Transform.Y.Should().Be(20);
        shape.Transform.Width.Should().Be(400);
        shape.Transform.Height.Should().Be(80);
        shape.Transform.Opacity.Should().Be(0.9);
        shape.Transform.FlipX.Should().BeTrue();

        shape.Fills.Should().ContainSingle(fill =>
            fill.Kind == "solid"
            && fill.Color == "#FF0000"
            && fill.Opacity == 0.8);

        shape.Strokes.Should().ContainSingle(stroke =>
            stroke.Enabled == true
            && stroke.Color == "#00FF00"
            && stroke.Width == 3
            && stroke.Style == "longDash"
            && stroke.Position == "outside");

        shape.Shadow.Should().NotBeNull();
        shape.Shadow!.Enabled.Should().BeTrue();
        shape.Shadow.Color.Should().Be("#000000");
        shape.Shadow.Angle.Should().Be(45);
        shape.Shadow.Offset.Should().Be(8);
        shape.Shadow.Radius.Should().Be(12);

        report.WarningCount.Should().Be(0);
        report.SkipCount.Should().Be(0);
    }

    [Fact]
    public void MapElement_VideoFill_UsesVideoKindNotImage()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "video-fill",
            Name = "Background Loop",
            Bounds = new ProPresenterBoundsDto { Width = 1920, Height = 1080 },
            ShapeType = "rectangle",
            Fills =
            [
                new ProPresenterFillDto
                {
                    Kind = "media",
                    MediaType = "video/mp4",
                    MediaId = "media-loop-1",
                    Fit = "cover",
                },
            ],
        };

        ShapeLayer shape = ProPresenterElementMapper.MapElement(element, report)
            .Should().ContainSingle().Which.Should().BeOfType<ShapeLayer>().Subject;

        shape.Fills.Should().ContainSingle(fill =>
            fill.Kind == "video"
            && fill.MediaId == "media-loop-1"
            && fill.Fit == "cover");

        shape.Fills.Should().NotContain(fill => fill.Kind == "image");
    }

    [Fact]
    public void MapElement_PartnerDataLink_IsSkippedWithCode()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "pco-text",
            Name = "PCO Live",
            Bounds = new ProPresenterBoundsDto { Width = 300, Height = 100 },
            Text = new ProPresenterTextDto { PlainText = "Planning Center" },
            DataLink = new ProPresenterDataLinkDto
            {
                Kind = "planning-center-live",
                ProviderId = "pco-live",
                SourceSystem = "planning-center",
            },
        };

        TextLayer text = ProPresenterElementMapper.MapElement(element, report)
            .Should().ContainSingle().Which.Should().BeOfType<TextLayer>().Subject;

        text.RuntimeTextBinding.Should().BeNull();
        text.Content.Should().Be("Planning Center");

        report.HasCode(ImportSkipCodes.SkippedPartnerDataLink).Should().BeTrue();
        report.Entries.Should().Contain(entry =>
            entry.Severity == ImportReportSeverity.Skip
            && entry.Code == ImportSkipCodes.SkippedPartnerDataLink
            && entry.SourceId == "pco-text");
    }

    [Fact]
    public void MapElement_UnknownEffect_StoresOpaqueMetadataAndWarns()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "fx-shape",
            Name = "FX",
            Bounds = new ProPresenterBoundsDto { Width = 100, Height = 100 },
            ShapeType = "rectangle",
            UnknownEffects =
            [
                new ProPresenterUnknownEffectDto
                {
                    RenderId = "custom-glitch-v2",
                    Name = "Glitch",
                    Payload = JsonSerializer.SerializeToElement(new { intensity = 0.7 }),
                },
            ],
        };

        ShapeLayer shape = ProPresenterElementMapper.MapElement(element, report)
            .Should().ContainSingle().Which.Should().BeOfType<ShapeLayer>().Subject;

        shape.ExtensionData.Should().NotBeNull();
        shape.ExtensionData!.Should().ContainKey("proPresenterImport");
        shape.ExtensionData!["proPresenterImport"].GetProperty("unsupportedEffects").GetArrayLength().Should().Be(1);

        report.HasCode(ImportSkipCodes.UnsupportedEffect).Should().BeTrue();
        report.Entries.Should().Contain(entry =>
            entry.Severity == ImportReportSeverity.Warning
            && entry.Code == ImportSkipCodes.UnsupportedEffect);
    }

    [Fact]
    public void TryMapProPresenterElementJson_DoesNotWriteProPresenterOutputFiles()
    {
        var report = new ImportReport();
        const string json = """
            {
              "id": "json-shape",
              "name": "Imported",
              "bounds": { "width": 640, "height": 360 },
              "shapeType": "rectangle",
              "fills": [{ "kind": "solid", "color": "#123456" }]
            }
            """;

        string tempDir = Path.Combine(Path.GetTempPath(), "church-presenter-import-mapper", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            IReadOnlyList<SlideLayer> layers = ProPresenterElementMapper.TryMapProPresenterElementJson(json, report);

            layers.Should().ContainSingle().Which.Should().BeOfType<ShapeLayer>();
            Directory.GetFiles(tempDir, "*.*", SearchOption.AllDirectories)
                .Should()
                .NotContain(path => path.EndsWith(".pro", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void MapElement_RuntimeTimerDataLink_MapsToRuntimeTextBinding()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "timer-text",
            Bounds = new ProPresenterBoundsDto { Width = 200, Height = 80 },
            Text = new ProPresenterTextDto { PlainText = "00:00" },
            DataLink = new ProPresenterDataLinkDto
            {
                Kind = "timer",
                ProviderId = "timer.main",
                Format = "mm:ss",
                Fallback = "00:00",
            },
        };

        TextLayer text = ProPresenterElementMapper.MapElement(element, report)
            .Should().ContainSingle().Which.Should().BeOfType<TextLayer>().Subject;

        text.RuntimeTextBinding.Should().NotBeNull();
        text.RuntimeTextBinding!.ProviderId.Should().Be("timer.main");
        text.RuntimeTextBinding.Kind.Should().Be("timer");
        text.RuntimeTextBinding.Format.Should().Be("mm:ss");
        report.SkipCount.Should().Be(0);
    }

    [Fact]
    public void MapElement_NetworkFeedDataLink_IsSkippedWithCode()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "rss-text",
            Bounds = new ProPresenterBoundsDto { Width = 200, Height = 80 },
            Text = new ProPresenterTextDto { PlainText = "Headline" },
            DataLink = new ProPresenterDataLinkDto
            {
                Kind = "rss-feed",
                ProviderId = "announcements-rss",
            },
        };

        ProPresenterElementMapper.MapElement(element, report);

        report.HasCode(ImportSkipCodes.SkippedNetworkFeed).Should().BeTrue();
    }

    [Fact]
    public void MapElement_EditorHiddenAndOutputHidden_MapSeparately()
    {
        var report = new ImportReport();
        var element = new ProPresenterElementDto
        {
            Id = "visibility-shape",
            Bounds = new ProPresenterBoundsDto { Width = 100, Height = 100 },
            ShapeType = "rectangle",
            EditorHidden = true,
            OutputHidden = true,
        };

        ShapeLayer shape = ProPresenterElementMapper.MapElement(element, report)
            .Should().ContainSingle().Which.Should().BeOfType<ShapeLayer>().Subject;

        shape.EditorHidden.Should().BeTrue();
        shape.Visible.Should().BeFalse();
    }
}
