using System.Text.Json.Serialization;

namespace ChurchPresenter.Models.Editor;

/// <summary>Per-slide guideline in presentation pixel space (host-only editor chrome, persisted on slide).</summary>
public sealed class SlideGuide
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary><c>horizontal</c> or <c>vertical</c>.</summary>
    [JsonPropertyName("axis")]
    public string Axis { get; set; } = "horizontal";

    [JsonPropertyName("position")]
    public double Position { get; set; }
}

public enum SlideGuideAxis
{
    Horizontal,
    Vertical,
}

public static class SlideGuideAxisExtensions
{
    public static string ToWireValue(this SlideGuideAxis axis) =>
        axis == SlideGuideAxis.Vertical ? "vertical" : "horizontal";

    public static SlideGuideAxis ParseAxis(string? axis) =>
        string.Equals(axis, "vertical", StringComparison.OrdinalIgnoreCase)
            ? SlideGuideAxis.Vertical
            : SlideGuideAxis.Horizontal;
}
