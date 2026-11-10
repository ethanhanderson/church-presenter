using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Services.Import;

/// <summary>
/// JSON-serializable stand-in for ProPresenter <c>Graphics.Element</c> used by import mappers
/// before a native protobuf parser exists.
/// </summary>
public sealed class ProPresenterElementDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("bounds")]
    public ProPresenterBoundsDto? Bounds { get; set; }

    [JsonPropertyName("rotation")]
    public double? Rotation { get; set; }

    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }

    [JsonPropertyName("locked")]
    public bool? Locked { get; set; }

    [JsonPropertyName("editorHidden")]
    public bool? EditorHidden { get; set; }

    [JsonPropertyName("outputHidden")]
    public bool? OutputHidden { get; set; }

    [JsonPropertyName("flipX")]
    public bool? FlipX { get; set; }

    [JsonPropertyName("flipY")]
    public bool? FlipY { get; set; }

    [JsonPropertyName("blendMode")]
    public string? BlendMode { get; set; }

    [JsonPropertyName("shapeType")]
    public string? ShapeType { get; set; }

    [JsonPropertyName("roundness")]
    public double? Roundness { get; set; }

    [JsonPropertyName("pointCount")]
    public int? PointCount { get; set; }

    [JsonPropertyName("innerRadius")]
    public double? InnerRadius { get; set; }

    [JsonPropertyName("sideCount")]
    public int? SideCount { get; set; }

    [JsonPropertyName("path")]
    public ProPresenterPathDto? Path { get; set; }

    [JsonPropertyName("fills")]
    public List<ProPresenterFillDto>? Fills { get; set; }

    [JsonPropertyName("stroke")]
    public ProPresenterStrokeDto? Stroke { get; set; }

    [JsonPropertyName("shadow")]
    public ProPresenterShadowDto? Shadow { get; set; }

    [JsonPropertyName("feather")]
    public ProPresenterFeatherDto? Feather { get; set; }

    [JsonPropertyName("text")]
    public ProPresenterTextDto? Text { get; set; }

    [JsonPropertyName("dataLink")]
    public ProPresenterDataLinkDto? DataLink { get; set; }

    [JsonPropertyName("visibilityLink")]
    public ProPresenterVisibilityLinkDto? VisibilityLink { get; set; }

    [JsonPropertyName("media")]
    public ProPresenterMediaDto? Media { get; set; }

    [JsonPropertyName("unknownEffects")]
    public List<ProPresenterUnknownEffectDto>? UnknownEffects { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class ProPresenterBoundsDto
{
    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }

    [JsonPropertyName("width")]
    public double Width { get; set; }

    [JsonPropertyName("height")]
    public double Height { get; set; }
}

public sealed class ProPresenterPathDto
{
    [JsonPropertyName("shapeType")]
    public string? ShapeType { get; set; }

    [JsonPropertyName("pathData")]
    public string? PathData { get; set; }

    [JsonPropertyName("viewBox")]
    public string? ViewBox { get; set; }

    [JsonPropertyName("fillRule")]
    public string? FillRule { get; set; }
}

public sealed class ProPresenterFillDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }

    [JsonPropertyName("gradient")]
    public ProPresenterGradientDto? Gradient { get; set; }

    [JsonPropertyName("mediaId")]
    public string? MediaId { get; set; }

    [JsonPropertyName("mediaType")]
    public string? MediaType { get; set; }

    [JsonPropertyName("fit")]
    public string? Fit { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("sourceId")]
    public string? SourceId { get; set; }

    [JsonPropertyName("objectId")]
    public string? ObjectId { get; set; }

    [JsonPropertyName("loop")]
    public bool? Loop { get; set; }

    [JsonPropertyName("muted")]
    public bool? Muted { get; set; }
}

public sealed class ProPresenterGradientDto
{
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("angle")]
    public double? Angle { get; set; }

    [JsonPropertyName("stops")]
    public List<ProPresenterGradientStopDto>? Stops { get; set; }
}

public sealed class ProPresenterGradientStopDto
{
    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("position")]
    public double Position { get; set; }
}

public sealed class ProPresenterStrokeDto
{
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }

    [JsonPropertyName("width")]
    public double? Width { get; set; }

    [JsonPropertyName("style")]
    public string? Style { get; set; }

    [JsonPropertyName("position")]
    public string? Position { get; set; }

    [JsonPropertyName("dashPattern")]
    public List<double>? DashPattern { get; set; }
}

public sealed class ProPresenterShadowDto
{
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }

    [JsonPropertyName("angle")]
    public double? Angle { get; set; }

    [JsonPropertyName("offset")]
    public double? Offset { get; set; }

    [JsonPropertyName("radius")]
    public double? Radius { get; set; }
}

public sealed class ProPresenterFeatherDto
{
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    [JsonPropertyName("radius")]
    public double? Radius { get; set; }

    [JsonPropertyName("style")]
    public string? Style { get; set; }
}

public sealed class ProPresenterTextDto
{
    [JsonPropertyName("plainText")]
    public string? PlainText { get; set; }

    [JsonPropertyName("rtfData")]
    public string? RtfData { get; set; }

    [JsonPropertyName("runs")]
    public List<ProPresenterTextRunDto>? Runs { get; set; }

    [JsonPropertyName("scaleBehavior")]
    public string? ScaleBehavior { get; set; }

    [JsonPropertyName("alignment")]
    public string? Alignment { get; set; }

    [JsonPropertyName("verticalAlignment")]
    public string? VerticalAlignment { get; set; }

    [JsonPropertyName("fontFamily")]
    public string? FontFamily { get; set; }

    [JsonPropertyName("fontSize")]
    public double? FontSize { get; set; }

    [JsonPropertyName("fontWeight")]
    public int? FontWeight { get; set; }

    [JsonPropertyName("italic")]
    public bool? Italic { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("shadow")]
    public ProPresenterTextShadowDto? Shadow { get; set; }

    [JsonPropertyName("outline")]
    public ProPresenterTextOutlineDto? Outline { get; set; }

    [JsonPropertyName("padding")]
    public double? Padding { get; set; }
}

public sealed class ProPresenterTextRunDto
{
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("fontFamily")]
    public string? FontFamily { get; set; }

    [JsonPropertyName("fontSize")]
    public double? FontSize { get; set; }

    [JsonPropertyName("fontWeight")]
    public int? FontWeight { get; set; }

    [JsonPropertyName("italic")]
    public bool? Italic { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }
}

public sealed class ProPresenterTextShadowDto
{
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }

    [JsonPropertyName("angle")]
    public double? Angle { get; set; }

    [JsonPropertyName("offset")]
    public double? Offset { get; set; }

    [JsonPropertyName("radius")]
    public double? Radius { get; set; }
}

public sealed class ProPresenterTextOutlineDto
{
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; set; }

    [JsonPropertyName("color")]
    public string? Color { get; set; }

    [JsonPropertyName("width")]
    public double? Width { get; set; }
}

public sealed class ProPresenterDataLinkDto
{
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("providerId")]
    public string? ProviderId { get; set; }

    [JsonPropertyName("format")]
    public string? Format { get; set; }

    [JsonPropertyName("fallback")]
    public string? Fallback { get; set; }

    [JsonPropertyName("sourceSystem")]
    public string? SourceSystem { get; set; }
}

public sealed class ProPresenterVisibilityLinkDto
{
    [JsonPropertyName("providerId")]
    public string? ProviderId { get; set; }

    [JsonPropertyName("invert")]
    public bool? Invert { get; set; }
}

public sealed class ProPresenterMediaDto
{
    [JsonPropertyName("mediaId")]
    public string? MediaId { get; set; }

    [JsonPropertyName("mediaType")]
    public string? MediaType { get; set; }

    [JsonPropertyName("fit")]
    public string? Fit { get; set; }

    [JsonPropertyName("loop")]
    public bool? Loop { get; set; }

    [JsonPropertyName("muted")]
    public bool? Muted { get; set; }

    [JsonPropertyName("autoplay")]
    public bool? Autoplay { get; set; }
}

public sealed class ProPresenterUnknownEffectDto
{
    [JsonPropertyName("renderId")]
    public string? RenderId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; set; }
}
