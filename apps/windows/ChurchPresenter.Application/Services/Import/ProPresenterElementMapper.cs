using System.Text.Json;
using System.Text.RegularExpressions;

using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Import;

/// <summary>
/// Maps ProPresenter <c>Graphics.Element</c>-like DTOs onto native <see cref="SlideLayer"/> models.
/// Host-neutral; does not read or write ProPresenter bundle formats.
/// </summary>
public static partial class ProPresenterElementMapper
{
    private const string ImportExtensionKey = "proPresenterImport";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly HashSet<string> SupportedRuntimeDataLinkKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "countdown",
        "countdown-to-time",
        "countdowntotime",
        "elapsed",
        "systemclock",
        "system-clock",
        "clock",
        "timer",
        "videocountdown",
        "video-countdown",
        "mediatimeremaining",
        "media-time-remaining",
        "scripturereference",
        "scripture-reference",
        "copyright",
        "customfield",
        "custom-field",
        "namedtextobject",
        "named-text-object",
        "named-object",
        "currentslidetext",
        "current-slide-text",
        "currentslide",
        "current-slide",
        "nextslidetext",
        "next-slide-text",
        "nextslide",
        "next-slide",
        "groupname",
        "groupcolor",
        "slidelabel",
        "playlistitem",
        "autoadvanceremaining",
        "capturestatus",
        "playbackmarker",
        "ticker",
    };

    private static readonly HashSet<string> PartnerDataLinkTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "planning-center",
        "planningcenter",
        "pco",
        "pco-live",
        "planning-center-live",
        "ccli",
        "ccli-network",
        "cclinetwork",
        "ccli-report",
        "cclireport",
        "songselect",
        "multitracks",
        "procontent",
        "resi",
    };

    private static readonly HashSet<string> NetworkFeedTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "rss",
        "rss-feed",
        "rssfeed",
        "network-feed",
        "networkfeed",
        "file-feed",
        "filefeed",
        "remote-feed",
        "remotefeed",
    };

    /// <summary>
    /// Parses JSON into a DTO and maps it to native slide layer(s).
    /// Ensures: empty JSON reports <c>EmptySource</c>; invalid JSON reports <c>UnknownFormat</c>; both return no layers and never throw.
    /// Ensures: JSON nested beyond <see cref="ImportLimits.MaxXmlDepth"/> reports <c>ParseDepth</c>. Gap: C534.
    /// Ensures: writes no file (I90).
    /// </summary>
    public static IReadOnlyList<SlideLayer> TryMapProPresenterElementJson(string json, ImportReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (string.IsNullOrWhiteSpace(json))
        {
            report.AddError(ImportSkipCodes.EmptySource, "ProPresenter element JSON was empty.");
            return Array.Empty<SlideLayer>();
        }

        try
        {
            ProPresenterElementDto? element = JsonSerializer.Deserialize<ProPresenterElementDto>(json, JsonOptions);
            if (element == null)
            {
                report.AddError(ImportSkipCodes.UnknownFormat, "ProPresenter element JSON did not deserialize.");
                return Array.Empty<SlideLayer>();
            }

            return MapElement(element, report);
        }
        catch (JsonException ex)
        {
            report.AddError(ImportSkipCodes.UnknownFormat, $"ProPresenter element JSON was invalid: {ex.Message}");
            return Array.Empty<SlideLayer>();
        }
    }

    /// <summary>
    /// Maps a parsed element DTO to one or more native slide layers.
    /// Ensures: returns native <see cref="SlideLayer"/> objects only (I90); a video fill gives a separate media layer.
    /// Ensures: unknown effects, partner data links, and network feeds are reported (<c>UnsupportedEffect</c>, <c>SkippedPartnerDataLink</c>,
    /// <c>SkippedNetworkFeed</c>) and kept as opaque extension data; never throws for unknown fields (IMP-026).
    /// Ensures: the extension data key is versioned. Gap: C532.
    /// </summary>
    public static IReadOnlyList<SlideLayer> MapElement(ProPresenterElementDto element, ImportReport report)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(report);

        string locator = ResolveLocator(element);
        SlideLayer layer = CreateLayer(element, report, locator);
        ApplyCommonProperties(layer, element, report, locator);

        if (ShouldEmitDedicatedMediaLayer(element))
        {
            MediaLayer mediaLayer = CreateMediaLayer(element, report, locator);
            return [layer, mediaLayer];
        }

        return [layer];
    }

    private static SlideLayer CreateLayer(ProPresenterElementDto element, ImportReport report, string locator)
    {
        if (HasTextContent(element))
            return CreateTextLayer(element, report, locator);

        if (IsVectorPath(element))
            return CreateVectorLayer(element, report, locator);

        return CreateShapeLayer(element, report, locator);
    }

    private static TextLayer CreateTextLayer(ProPresenterElementDto element, ImportReport report, string locator)
    {
        ProPresenterTextDto text = element.Text!;
        string content = ResolveTextContent(text, report, locator);

        TextLayer layer = new()
        {
            Content = content,
            Style = MapTextStyle(text),
            TextFit = MapTextScaleBehavior(text.ScaleBehavior),
        };

        if (text.Padding is double padding)
            layer.Padding = padding;

        return layer;
    }

    private static ShapeLayer CreateShapeLayer(ProPresenterElementDto element, ImportReport report, string locator)
    {
        ShapeLayer layer = new()
        {
            ShapeType = MapShapeType(element.ShapeType ?? element.Path?.ShapeType),
        };

        ProPresenterFillDto? primaryFill = element.Fills?.FirstOrDefault(static fill => fill.Enabled is not false);
        if (primaryFill != null)
        {
            layer.Style = new ShapeStyleModel
            {
                Fill = primaryFill.Color ?? "#FFFFFF",
                FillOpacity = primaryFill.Opacity ?? 1d,
            };
        }

        return layer;
    }

    private static VectorLayer CreateVectorLayer(ProPresenterElementDto element, ImportReport report, string locator)
    {
        return new VectorLayer
        {
            Path = element.Path!.PathData ?? string.Empty,
            ViewBox = element.Path.ViewBox,
            FillRule = element.Path.FillRule,
        };
    }

    private static MediaLayer CreateMediaLayer(ProPresenterElementDto element, ImportReport report, string locator)
    {
        ProPresenterMediaDto media = element.Media!;
        string mediaType = NormalizeMediaType(media.MediaType);
        return new MediaLayer
        {
            Id = CreateChildId(element.Id, "media"),
            Name = string.IsNullOrWhiteSpace(element.Name) ? "Media" : $"{element.Name} Media",
            MediaId = media.MediaId ?? string.Empty,
            MediaType = mediaType,
            Fit = media.Fit ?? "contain",
            Loop = media.Loop,
            Muted = media.Muted,
            Autoplay = media.Autoplay,
            Transform = MapTransform(element),
            Visible = element.OutputHidden != true,
            EditorHidden = element.EditorHidden == true,
            Locked = element.Locked == true,
        };
    }

    private static void ApplyCommonProperties(
        SlideLayer layer,
        ProPresenterElementDto element,
        ImportReport report,
        string locator)
    {
        layer.Id = string.IsNullOrWhiteSpace(element.Id) ? Guid.NewGuid().ToString("N") : element.Id!;
        layer.Name = string.IsNullOrWhiteSpace(element.Name) ? InferDefaultName(layer) : element.Name!;
        layer.Locked = element.Locked == true;
        layer.EditorHidden = element.EditorHidden == true;
        layer.Visible = element.OutputHidden != true;
        layer.BlendMode = MapBlendMode(element.BlendMode);
        layer.Transform = MapTransform(element);
        layer.Fills = MapFills(element.Fills, report, locator);
        layer.Strokes = MapStroke(element.Stroke);
        layer.Shadow = MapObjectShadow(element.Shadow);
        layer.Feather = MapFeather(element.Feather);
        layer.VisibilityLink = MapVisibilityLink(element.VisibilityLink);

        if (layer is TextLayer textLayer)
            ApplyDataLink(textLayer, element.DataLink, report, locator);

        StoreUnknownEffects(layer, element, report, locator);
    }

    private static void ApplyDataLink(
        TextLayer layer,
        ProPresenterDataLinkDto? dataLink,
        ImportReport report,
        string locator)
    {
        if (dataLink == null)
            return;

        if (IsPartnerDataLink(dataLink))
        {
            report.AddSkip(
                ImportSkipCodes.SkippedPartnerDataLink,
                $"Skipped partner data link '{ResolveDataLinkLabel(dataLink)}'.",
                locator,
                layer.Id);
            return;
        }

        if (IsNetworkFeedDataLink(dataLink))
        {
            report.AddSkip(
                ImportSkipCodes.SkippedNetworkFeed,
                $"Skipped network feed data link '{ResolveDataLinkLabel(dataLink)}'.",
                locator,
                layer.Id);
            return;
        }

        if (!TryMapRuntimeDataLink(dataLink, out RuntimeTextBinding? binding))
            return;

        layer.RuntimeTextBinding = binding;
        if (!string.IsNullOrWhiteSpace(binding.Fallback))
            layer.Content = binding.Fallback!;
    }

    private static bool TryMapRuntimeDataLink(
        ProPresenterDataLinkDto dataLink,
        out RuntimeTextBinding binding)
    {
        binding = new RuntimeTextBinding();

        string? kind = NormalizeDataLinkKind(dataLink.Kind);
        string? providerId = string.IsNullOrWhiteSpace(dataLink.ProviderId) ? kind : dataLink.ProviderId;

        if (string.IsNullOrWhiteSpace(providerId))
            return false;

        if (!SupportedRuntimeDataLinkKinds.Contains(kind ?? providerId))
            return false;

        binding.ProviderId = providerId;
        binding.Kind = kind ?? providerId;
        binding.Format = dataLink.Format;
        binding.Fallback = dataLink.Fallback;
        return true;
    }

    private static List<LayerFillModel>? MapFills(
        IReadOnlyList<ProPresenterFillDto>? fills,
        ImportReport report,
        string locator)
    {
        if (fills == null || fills.Count == 0)
            return null;

        List<LayerFillModel> mapped = [];
        foreach (ProPresenterFillDto fill in fills)
        {
            LayerFillModel model = new()
            {
                Id = string.IsNullOrWhiteSpace(fill.Id) ? Guid.NewGuid().ToString("N") : fill.Id!,
                Kind = MapFillKind(fill),
                Enabled = fill.Enabled ?? true,
                Color = fill.Color ?? "#FFFFFF",
                Opacity = fill.Opacity ?? 1,
                MediaId = fill.MediaId,
                Fit = fill.Fit,
                Url = fill.Url,
                SourceId = fill.SourceId,
                ObjectId = fill.ObjectId,
            };

            if (fill.Gradient?.Stops?.Count > 0)
            {
                model.Gradient = new FillGradientModel
                {
                    Angle = fill.Gradient.Angle,
                    Stops = fill.Gradient.Stops
                        .Select(static stop => new GradientStop
                        {
                            Color = stop.Color ?? "#000000",
                            Position = stop.Position,
                        })
                        .ToList(),
                };
            }

            mapped.Add(model);
        }

        return mapped;
    }

    private static string MapFillKind(ProPresenterFillDto fill)
    {
        string raw = (fill.Kind ?? fill.MediaType ?? "solid").Trim();
        return raw.ToLowerInvariant() switch
        {
            "solid" or "color" => "solid",
            "linear" or "lineargradient" or "linear-gradient" => "linearGradient",
            "radial" or "radialgradient" or "radial-gradient" => "radialGradient",
            "angle" or "anglegradient" or "angle-gradient" => "angleGradient",
            "diamond" or "diamondgradient" or "diamond-gradient" => "diamondGradient",
            "image" or "picture" or "still" => "image",
            "video" or "movie" or "looping-video" => "video",
            "live" or "liveinput" or "live-input" or "live_video" or "live-video" => "liveInput",
            "web" or "webcontent" or "web-content" or "web_content" => "web",
            "objectref" or "object-ref" or "object_ref" => "objectRef",
            "backgroundblur" or "background-blur" or "background_blur" or "blur" => "backgroundBlur",
            "backgroundinvert" or "background-invert" or "background_invert" or "invert" => "backgroundInvert",
            _ when IsVideoMediaType(fill.MediaType) => "video",
            _ when IsImageMediaType(fill.MediaType) => "image",
            _ => "solid",
        };
    }

    private static List<LayerStrokeModel>? MapStroke(ProPresenterStrokeDto? stroke)
    {
        if (stroke == null || stroke.Enabled == false)
            return null;

        return
        [
            new LayerStrokeModel
            {
                Id = "stroke",
                Enabled = true,
                Color = stroke.Color ?? "#000000",
                Opacity = stroke.Opacity ?? 1,
                Width = stroke.Width ?? 1,
                Style = MapStrokeStyle(stroke.Style),
                Position = MapStrokePosition(stroke.Position),
                DashPattern = stroke.DashPattern,
            },
        ];
    }

    private static LayerShadowModel? MapObjectShadow(ProPresenterShadowDto? shadow)
    {
        if (shadow == null || shadow.Enabled == false)
            return null;

        return new LayerShadowModel
        {
            Enabled = true,
            Color = shadow.Color ?? "#000000",
            Opacity = shadow.Opacity ?? 0.5,
            Angle = shadow.Angle ?? 0,
            Offset = shadow.Offset ?? 0,
            Radius = shadow.Radius ?? 0,
        };
    }

    private static LayerFeatherModel? MapFeather(ProPresenterFeatherDto? feather)
    {
        if (feather == null || feather.Enabled == false)
            return null;

        return new LayerFeatherModel
        {
            Enabled = true,
            Radius = feather.Radius ?? 0,
            Style = MapFeatherStyle(feather.Style),
        };
    }

    private static VisibilityLinkModel? MapVisibilityLink(ProPresenterVisibilityLinkDto? visibilityLink)
    {
        if (visibilityLink == null || string.IsNullOrWhiteSpace(visibilityLink.ProviderId))
            return null;

        return new VisibilityLinkModel
        {
            ProviderId = visibilityLink.ProviderId,
            Invert = visibilityLink.Invert,
        };
    }

    private static TextStyleModel MapTextStyle(ProPresenterTextDto text)
    {
        TextStyleModel style = new()
        {
            Color = text.Color ?? "#FFFFFF",
            Alignment = MapHorizontalAlignment(text.Alignment),
            VerticalAlignment = MapVerticalAlignment(text.VerticalAlignment),
            Font = new TextFontModel
            {
                Family = text.FontFamily ?? "Segoe UI",
                Size = text.FontSize ?? 72,
                Weight = text.FontWeight ?? 400,
                Italic = text.Italic == true,
            },
        };

        if (text.Shadow != null)
        {
            style.Shadow = new TextShadowModel
            {
                Enabled = text.Shadow.Enabled == true,
                Color = text.Shadow.Color ?? "#000000",
                OffsetX = PolarToOffsetX(text.Shadow.Angle, text.Shadow.Offset),
                OffsetY = PolarToOffsetY(text.Shadow.Angle, text.Shadow.Offset),
                Blur = text.Shadow.Radius ?? 0,
            };
        }

        if (text.Outline != null)
        {
            style.Outline = new TextOutlineModel
            {
                Enabled = text.Outline.Enabled == true,
                Color = text.Outline.Color ?? "#000000",
                Width = text.Outline.Width ?? 0,
            };
        }

        return style;
    }

    private static LayerTransformModel MapTransform(ProPresenterElementDto element)
    {
        ProPresenterBoundsDto bounds = element.Bounds ?? new ProPresenterBoundsDto();
        return new LayerTransformModel
        {
            X = bounds.X,
            Y = bounds.Y,
            Width = bounds.Width,
            Height = bounds.Height,
            Rotation = element.Rotation ?? 0,
            Opacity = element.Opacity ?? 1,
            FlipX = element.FlipX,
            FlipY = element.FlipY,
        };
    }

    private static void StoreUnknownEffects(
        SlideLayer layer,
        ProPresenterElementDto element,
        ImportReport report,
        string locator)
    {
        if (element.UnknownEffects == null || element.UnknownEffects.Count == 0)
            return;

        layer.ExtensionData ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var payload = element.UnknownEffects
            .Select(static effect => new
            {
                effect.RenderId,
                effect.Name,
                effect.Payload,
            })
            .ToArray();

        layer.ExtensionData[ImportExtensionKey] = JsonSerializer.SerializeToElement(
            new { unsupportedEffects = payload },
            JsonOptions);

        foreach (ProPresenterUnknownEffectDto effect in element.UnknownEffects)
        {
            report.AddWarning(
                ImportSkipCodes.UnsupportedEffect,
                $"Stored unsupported effect '{effect.RenderId ?? effect.Name ?? "unknown"}' as opaque import metadata.",
                locator,
                layer.Id);
        }
    }

    private static string ResolveTextContent(ProPresenterTextDto text, ImportReport report, string locator)
    {
        if (!string.IsNullOrWhiteSpace(text.PlainText))
            return text.PlainText;

        if (text.Runs?.Count > 0)
            return string.Concat(text.Runs.Select(static run => run.Text));

        if (string.IsNullOrWhiteSpace(text.RtfData))
            return string.Empty;

        string plain = RtfPlainTextExtractor.Extract(text.RtfData);
        if (string.IsNullOrWhiteSpace(plain))
        {
            report.AddWarning(
                ImportSkipCodes.RtfNotSupported,
                "RTF text could not be converted to plain text.",
                locator);
        }

        return plain;
    }

    private static bool HasTextContent(ProPresenterElementDto element) =>
        element.Text != null
        && (
            !string.IsNullOrWhiteSpace(element.Text.PlainText)
            || !string.IsNullOrWhiteSpace(element.Text.RtfData)
            || element.Text.Runs?.Count > 0
            || element.DataLink != null);

    private static bool IsVectorPath(ProPresenterElementDto element) =>
        element.Path != null
        && !string.IsNullOrWhiteSpace(element.Path.PathData)
        && string.IsNullOrWhiteSpace(element.ShapeType)
        && string.IsNullOrWhiteSpace(element.Path.ShapeType);

    private static bool ShouldEmitDedicatedMediaLayer(ProPresenterElementDto element) =>
        element.Media != null
        && !string.IsNullOrWhiteSpace(element.Media.MediaId)
        && !HasTextContent(element);

    private static bool IsPartnerDataLink(ProPresenterDataLinkDto dataLink)
    {
        foreach (string token in EnumerateDataLinkTokens(dataLink))
        {
            if (PartnerDataLinkTokens.Contains(token))
                return true;
        }

        return false;
    }

    private static bool IsNetworkFeedDataLink(ProPresenterDataLinkDto dataLink)
    {
        foreach (string token in EnumerateDataLinkTokens(dataLink))
        {
            if (NetworkFeedTokens.Contains(token))
                return true;
        }

        return false;
    }

    private static IEnumerable<string> EnumerateDataLinkTokens(ProPresenterDataLinkDto dataLink)
    {
        if (!string.IsNullOrWhiteSpace(dataLink.Kind))
            yield return NormalizeDataLinkKind(dataLink.Kind)!;

        if (!string.IsNullOrWhiteSpace(dataLink.ProviderId))
            yield return dataLink.ProviderId;

        if (!string.IsNullOrWhiteSpace(dataLink.SourceSystem))
            yield return dataLink.SourceSystem;
    }

    private static string? NormalizeDataLinkKind(string? kind) =>
        string.IsNullOrWhiteSpace(kind)
            ? null
            : kind.Trim().Replace('_', '-').Replace(' ', '-');

    private static string ResolveDataLinkLabel(ProPresenterDataLinkDto dataLink) =>
        dataLink.Kind
        ?? dataLink.ProviderId
        ?? dataLink.SourceSystem
        ?? "unknown";

    private static string ResolveLocator(ProPresenterElementDto element) =>
        string.IsNullOrWhiteSpace(element.Name)
            ? element.Id ?? "element"
            : element.Name!;

    private static string InferDefaultName(SlideLayer layer) => layer switch
    {
        TextLayer => "Text",
        ShapeLayer => "Shape",
        VectorLayer => "Vector",
        MediaLayer => "Media",
        _ => "Object",
    };

    private static string CreateChildId(string? parentId, string suffix) =>
        string.IsNullOrWhiteSpace(parentId)
            ? Guid.NewGuid().ToString("N")
            : $"{parentId}-{suffix}";

    private static string MapShapeType(string? shapeType) =>
        string.IsNullOrWhiteSpace(shapeType)
            ? "rectangle"
            : shapeType.Trim() switch
            {
                "rounded" or "roundedrect" or "rounded-rect" or "roundedrectangle" => "roundedRectangle",
                "circle" => "ellipse",
                "triangle" => "isoscelesTriangle",
                _ => shapeType.Trim(),
            };

    private static string? MapBlendMode(string? blendMode) =>
        string.IsNullOrWhiteSpace(blendMode)
            ? null
            : blendMode.Trim().ToLowerInvariant() switch
            {
                "normal" => "normal",
                "multiply" => "multiply",
                "screen" => "screen",
                "overlay" => "overlay",
                "darken" => "darken",
                "lighten" => "lighten",
                "pluslighter" or "plus-lighter" => "plusLighter",
                _ => "normal",
            };

    private static string MapStrokeStyle(string? style) =>
        string.IsNullOrWhiteSpace(style)
            ? "solid"
            : style.Trim().ToLowerInvariant() switch
            {
                "square-dash" or "squaredash" => "squareDash",
                "short-dash" or "shortdash" => "shortDash",
                "long-dash" or "longdash" => "longDash",
                _ => "solid",
            };

    private static string? MapStrokePosition(string? position) =>
        string.IsNullOrWhiteSpace(position)
            ? "center"
            : position.Trim().ToLowerInvariant() switch
            {
                "inside" => "inside",
                "outside" => "outside",
                _ => "center",
            };

    private static string MapFeatherStyle(string? style) =>
        string.IsNullOrWhiteSpace(style)
            ? "center"
            : style.Trim().ToLowerInvariant() switch
            {
                "inside" => "inside",
                "outside" => "outside",
                _ => "center",
            };

    private static string? MapTextScaleBehavior(string? scaleBehavior) =>
        string.IsNullOrWhiteSpace(scaleBehavior)
            ? null
            : scaleBehavior.Trim().ToLowerInvariant() switch
            {
                "none" => "none",
                "fitboxtotext" or "fit-box-to-text" => "fitBoxToText",
                "shrinktofit" or "shrink-to-fit" => "shrinkToFit",
                "growtofit" or "grow-to-fit" => "growToFit",
                "shrinkorgrowtofit" or "shrink-or-grow-to-fit" => "shrinkOrGrowToFit",
                _ => null,
            };

    private static string MapHorizontalAlignment(string? alignment) =>
        string.IsNullOrWhiteSpace(alignment) ? "left" : alignment.Trim().ToLowerInvariant();

    private static string MapVerticalAlignment(string? alignment) =>
        string.IsNullOrWhiteSpace(alignment) ? "top" : alignment.Trim().ToLowerInvariant();

    private static string NormalizeMediaType(string? mediaType) =>
        IsVideoMediaType(mediaType) ? "video" : "image";

    private static bool IsVideoMediaType(string? mediaType) =>
        !string.IsNullOrWhiteSpace(mediaType)
        && mediaType.Contains("video", StringComparison.OrdinalIgnoreCase);

    private static bool IsImageMediaType(string? mediaType) =>
        !string.IsNullOrWhiteSpace(mediaType)
        && (
            mediaType.Contains("image", StringComparison.OrdinalIgnoreCase)
            || mediaType.Contains("picture", StringComparison.OrdinalIgnoreCase)
            || mediaType.Contains("still", StringComparison.OrdinalIgnoreCase));

    private static double PolarToOffsetX(double? angleDegrees, double? offset) =>
        (offset ?? 0) * Math.Cos((angleDegrees ?? 0) * Math.PI / 180d);

    private static double PolarToOffsetY(double? angleDegrees, double? offset) =>
        (offset ?? 0) * Math.Sin((angleDegrees ?? 0) * Math.PI / 180d);

    private static partial class RtfPlainTextExtractor
    {
        [GeneratedRegex(@"\\par[d]?", RegexOptions.IgnoreCase)]
        private static partial Regex ParagraphRegex();

        [GeneratedRegex(@"\\'[0-9a-fA-F]{2}")]
        private static partial Regex HexCharRegex();

        [GeneratedRegex(@"\\[a-z]+\d* ?|-?\d+ ?")]
        private static partial Regex ControlWordRegex();

        [GeneratedRegex(@"[{}]")]
        private static partial Regex BraceRegex();

        public static string Extract(string rtf)
        {
            if (string.IsNullOrWhiteSpace(rtf))
                return string.Empty;

            string text = rtf;
            text = ParagraphRegex().Replace(text, Environment.NewLine);
            text = HexCharRegex().Replace(text, static match =>
            {
                string hex = match.Value[2..];
                return char.ConvertFromUtf32(Convert.ToInt32(hex, 16));
            });
            text = ControlWordRegex().Replace(text, string.Empty);
            text = BraceRegex().Replace(text, string.Empty);
            return text.Trim();
        }
    }
}
