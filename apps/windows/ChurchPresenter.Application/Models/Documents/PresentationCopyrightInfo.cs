using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Models.Documents;

/// <summary>ProPresenter-style copyright metadata stored on the presentation manifest.</summary>
public sealed class PresentationCopyrightInfo
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("authors")]
    public List<string>? Authors { get; set; }

    [JsonPropertyName("artist")]
    public string? Artist { get; set; }

    [JsonPropertyName("author")]
    public string? Author { get; set; }

    [JsonPropertyName("album")]
    public string? Album { get; set; }

    [JsonPropertyName("publisher")]
    public string? Publisher { get; set; }

    [JsonPropertyName("ccliNumber")]
    public string? CcliNumber { get; set; }

    [JsonPropertyName("year")]
    public string? Year { get; set; }

    [JsonPropertyName("licenseText")]
    public string? LicenseText { get; set; }

    [JsonPropertyName("showOnScreen")]
    public bool ShowOnScreen { get; set; }

    [JsonPropertyName("artworkMediaId")]
    public string? ArtworkMediaId { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
