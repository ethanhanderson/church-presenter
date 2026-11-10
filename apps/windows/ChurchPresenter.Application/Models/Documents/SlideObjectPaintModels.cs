using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Models.Documents;

/// <summary>
/// Slide-object paint-stack fields used by import mapping and native .cpres persistence.
/// </summary>
public abstract partial class SlideLayer
{
    [JsonPropertyName("editorHidden")]
    public bool EditorHidden { get; set; }

    [JsonPropertyName("outputVisibility")]
    public OutputVisibilityModel? OutputVisibility { get; set; }

    [JsonPropertyName("shadows")]
    public List<LayerShadowModel>? Shadows { get; set; }

    [JsonPropertyName("shadow")]
    public LayerShadowModel? Shadow { get; set; }

    [JsonPropertyName("feather")]
    public LayerFeatherModel? Feather { get; set; }

    [JsonPropertyName("visibilityLink")]
    public VisibilityLinkModel? VisibilityLink { get; set; }
}

public sealed partial class TextLayer
{
    /// <summary>
    /// Runtime data link (timer, clock, named object). Spec JSON name is <c>textBinding</c>;
    /// persisted as <c>runtimeTextBinding</c> until theme vs data-link migration owns <c>textBinding</c>.
    /// </summary>
    [JsonPropertyName("runtimeTextBinding")]
    public RuntimeTextBinding? RuntimeTextBinding { get; set; }

    /// <summary>Alias for <see cref="TextBinding"/> (theme role / textBlockId projection).</summary>
    [JsonIgnore]
    public ThemeTextBinding? ThemeTextBinding
    {
        get => TextBinding;
        set => TextBinding = value;
    }
}

public sealed class RuntimeTextBinding
{
    [JsonPropertyName("providerId")]
    public string? ProviderId { get; set; }

    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("format")]
    public string? Format { get; set; }

    [JsonPropertyName("fallback")]
    public string? Fallback { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class OutputVisibilityModel
{
    [JsonPropertyName("allowScreens")]
    public List<string>? AllowScreens { get; set; }

    [JsonPropertyName("denyScreens")]
    public List<string>? DenyScreens { get; set; }

    [JsonPropertyName("allowLooks")]
    public List<string>? AllowLooks { get; set; }

    [JsonPropertyName("denyLooks")]
    public List<string>? DenyLooks { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class VisibilityLinkModel
{
    [JsonPropertyName("providerId")]
    public string ProviderId { get; set; } = string.Empty;

    [JsonPropertyName("invert")]
    public bool? Invert { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class LayerShadowModel
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("color")]
    public string Color { get; set; } = "#000000";

    [JsonPropertyName("opacity")]
    public double Opacity { get; set; } = 0.5;

    [JsonPropertyName("angle")]
    public double Angle { get; set; }

    [JsonPropertyName("offset")]
    public double Offset { get; set; }

    [JsonPropertyName("radius")]
    public double Radius { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class LayerFeatherModel
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("radius")]
    public double Radius { get; set; }

    [JsonPropertyName("style")]
    public string Style { get; set; } = "center";

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
