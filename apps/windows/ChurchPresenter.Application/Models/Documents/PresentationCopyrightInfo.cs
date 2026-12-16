using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Models.Documents;

/// <summary>
/// Copyright metadata stored on the presentation manifest (AUTH-007, AUTH-082). Edited only in Presentation info, never
/// the Inspector. No licensing network and no usage reporting. <c>ccliNumber</c> is display-only and never required.
/// Gap: C406 (target <c>year</c> is <c>int?</c>; <c>artist</c>, <c>author</c>, <c>album</c>, <c>publisher</c> are not in the target).
/// </summary>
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
