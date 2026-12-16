using System.Text.Json;

using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Import;

namespace ChurchPresenter.App.Tests.Services.Import;

[TestClass]
public sealed class ProPresenterElementMapperTests
{
    [TestMethod]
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

        ShapeLayer shape = Assert.IsExactInstanceOfType<ShapeLayer>(Assert.ContainsSingle(layers));
        Assert.AreEqual("shape-1", shape.Id);
        Assert.AreEqual<double>(10, shape.Transform.X);
        Assert.AreEqual<double>(20, shape.Transform.Y);
        Assert.AreEqual<double>(400, shape.Transform.Width);
        Assert.AreEqual<double>(80, shape.Transform.Height);
        Assert.AreEqual(0.9, shape.Transform.Opacity);
        Assert.IsTrue(shape.Transform.FlipX);

        Assert.ContainsSingle(fill =>
            fill.Kind == "solid"
            && fill.Color == "#FF0000"
            && fill.Opacity == 0.8, shape.Fills!);

        Assert.ContainsSingle(stroke =>
            stroke.Enabled == true
            && stroke.Color == "#00FF00"
            && stroke.Width == 3
            && stroke.Style == "longDash"
            && stroke.Position == "outside", shape.Strokes!);

        Assert.IsNotNull(shape.Shadow);
        Assert.IsTrue(shape.Shadow!.Enabled);
        Assert.AreEqual("#000000", shape.Shadow.Color);
        Assert.AreEqual<double>(45, shape.Shadow.Angle);
        Assert.AreEqual<double>(8, shape.Shadow.Offset);
        Assert.AreEqual<double>(12, shape.Shadow.Radius);

        Assert.AreEqual(0, report.WarningCount);
        Assert.AreEqual(0, report.SkipCount);
    }

    [TestMethod]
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

        ShapeLayer shape = Assert.IsExactInstanceOfType<ShapeLayer>(Assert.ContainsSingle(ProPresenterElementMapper.MapElement(element, report)));

        Assert.ContainsSingle(fill =>
            fill.Kind == "video"
            && fill.MediaId == "media-loop-1"
            && fill.Fit == "cover", shape.Fills!);

        Assert.DoesNotContain(fill => fill.Kind == "image", shape.Fills!);
    }

    [TestMethod]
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

        TextLayer text = Assert.IsExactInstanceOfType<TextLayer>(Assert.ContainsSingle(ProPresenterElementMapper.MapElement(element, report)));

        Assert.IsNull(text.RuntimeTextBinding);
        Assert.AreEqual("Planning Center", text.Content);

        Assert.IsTrue(report.HasCode(ImportSkipCodes.SkippedPartnerDataLink));
        Assert.Contains(entry =>
            entry.Severity == ImportReportSeverity.Skip
            && entry.Code == ImportSkipCodes.SkippedPartnerDataLink
            && entry.SourceId == "pco-text", report.Entries);
    }

    [TestMethod]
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

        ShapeLayer shape = Assert.IsExactInstanceOfType<ShapeLayer>(Assert.ContainsSingle(ProPresenterElementMapper.MapElement(element, report)));

        Assert.IsNotNull(shape.ExtensionData);
        Assert.IsTrue((shape.ExtensionData!).ContainsKey("proPresenterImport"));
        Assert.AreEqual(1, shape.ExtensionData!["proPresenterImport"].GetProperty("unsupportedEffects").GetArrayLength());

        Assert.IsTrue(report.HasCode(ImportSkipCodes.UnsupportedEffect));
        Assert.Contains(entry =>
            entry.Severity == ImportReportSeverity.Warning
            && entry.Code == ImportSkipCodes.UnsupportedEffect, report.Entries);
    }

    [TestMethod]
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

            Assert.IsExactInstanceOfType<ShapeLayer>(Assert.ContainsSingle(layers));
            Assert.DoesNotContain(path => path.EndsWith(".pro", StringComparison.OrdinalIgnoreCase), Directory.GetFiles(tempDir, "*.*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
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

        TextLayer text = Assert.IsExactInstanceOfType<TextLayer>(Assert.ContainsSingle(ProPresenterElementMapper.MapElement(element, report)));

        Assert.IsNotNull(text.RuntimeTextBinding);
        Assert.AreEqual("timer.main", text.RuntimeTextBinding!.ProviderId);
        Assert.AreEqual("timer", text.RuntimeTextBinding.Kind);
        Assert.AreEqual("mm:ss", text.RuntimeTextBinding.Format);
        Assert.AreEqual(0, report.SkipCount);
    }

    [TestMethod]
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

        Assert.IsTrue(report.HasCode(ImportSkipCodes.SkippedNetworkFeed));
    }

    [TestMethod]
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

        ShapeLayer shape = Assert.IsExactInstanceOfType<ShapeLayer>(Assert.ContainsSingle(ProPresenterElementMapper.MapElement(element, report)));

        Assert.IsTrue(shape.EditorHidden);
        Assert.IsFalse(shape.Visible);
    }
}
