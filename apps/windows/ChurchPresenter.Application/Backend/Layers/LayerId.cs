using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Layers;

/// <summary>
/// Stable string identity of one output layer. Built-in layers use the fixed slugs in
/// <see cref="BuiltInLayerIds"/>. Custom layers use <c>custom-[a-z0-9-]{1,40}</c>.
/// </summary>
[JsonConverter(typeof(LayerIdJsonConverter))]
public readonly record struct LayerId(string Value)
{
    // \z, not $, so a trailing newline does not match.
    private static readonly Regex CustomPattern = new(@"^custom-[a-z0-9-]{1,40}\z", RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether a string is a valid custom layer id.
    /// Ensures: true only for text that matches <c>^custom-[a-z0-9-]{1,40}\z</c>. Null and empty text are invalid,
    /// and so is <c>default(LayerId).Value</c> (null).
    /// </summary>
    public static bool IsValidCustom(string? value) =>
        value is not null && CustomPattern.IsMatch(value);

    /// <summary>
    /// Turns persisted or operator text into a canonical layer id.
    /// Ensures: trims the text. A built-in slug matches case-insensitively. Legacy spellings also match and give the
    /// canonical slug, and only these: the canonical slug, the OutputLayerKind name such as "LiveVideo", and the slug with "-" replaced by "_" such as
    /// "live_video" (all case-insensitive). Other dash or underscore placement does not match. A valid custom id matches case-insensitively and the result is lower-cased. Otherwise false and
    /// <paramref name="id"/> is default.
    /// </summary>
    public static bool TryNormalize(string? raw, out LayerId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string trimmed = raw.Trim();
        string lower = trimmed.ToLowerInvariant();
        if (TryMatchBuiltIn(trimmed, out id))
            return true;

        if (!IsValidCustom(lower))
            return false;

        id = new LayerId(lower);
        return true;
    }


    // Accepted spellings of the built-in ids: slug, kind name, and slug with "-" as "_". Built once.
    private static readonly Dictionary<string, LayerId> BuiltInSpellings = CreateBuiltInSpellings();

    private static bool TryMatchBuiltIn(string text, out LayerId id) => BuiltInSpellings.TryGetValue(text, out id);

    private static Dictionary<string, LayerId> CreateBuiltInSpellings()
    {
        var spellings = new Dictionary<string, LayerId>(StringComparer.OrdinalIgnoreCase);
        foreach (OutputLayerKind kind in Enum.GetValues<OutputLayerKind>())
        {
            LayerId canonical = BuiltInLayerIds.For(kind);
            spellings[canonical.Value] = canonical;
            spellings[canonical.Value.Replace('-', '_')] = canonical;
            spellings[kind.ToString()] = canonical;
        }

        return spellings;
    }

    /// <summary>Whether this id is one of the fixed built-in slugs.</summary>
    public bool IsBuiltIn => BuiltInLayerIds.TryGetKind(this, out _);

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}

/// <summary>Fixed ids of the built-in layers and their link to <see cref="OutputLayerKind"/>.</summary>
public static class BuiltInLayerIds
{
    /// <summary>Live camera or input layer.</summary>
    public const string LiveVideo = "live-video";

    /// <summary>Media layer.</summary>
    public const string Media = "media";

    /// <summary>Slide layer.</summary>
    public const string Slide = "slide";

    /// <summary>Announcements layer.</summary>
    public const string Announcements = "announcements";

    /// <summary>Props layer.</summary>
    public const string Props = "props";

    /// <summary>Messages layer.</summary>
    public const string Messages = "messages";

    /// <summary>Mask layer.</summary>
    public const string Mask = "mask";

    /// <summary>Audio lane (non-visual).</summary>
    public const string Audio = "audio";

    /// <summary>Gets the built-in id for a layer kind. Ensures: every kind has one id.</summary>
    public static LayerId For(OutputLayerKind kind) => new(kind switch
    {
        OutputLayerKind.LiveVideo => LiveVideo,
        OutputLayerKind.Media => Media,
        OutputLayerKind.Slide => Slide,
        OutputLayerKind.Announcements => Announcements,
        OutputLayerKind.Props => Props,
        OutputLayerKind.Messages => Messages,
        OutputLayerKind.Mask => Mask,
        OutputLayerKind.Audio => Audio,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown layer kind."),
    });

    /// <summary>Gets the kind for a built-in id. Ensures: false and no meaningful kind for custom or unknown ids.</summary>
    public static bool TryGetKind(LayerId id, out OutputLayerKind kind)
    {
        switch (id.Value)
        {
            case LiveVideo: kind = OutputLayerKind.LiveVideo; return true;
            case Media: kind = OutputLayerKind.Media; return true;
            case Slide: kind = OutputLayerKind.Slide; return true;
            case Announcements: kind = OutputLayerKind.Announcements; return true;
            case Props: kind = OutputLayerKind.Props; return true;
            case Messages: kind = OutputLayerKind.Messages; return true;
            case Mask: kind = OutputLayerKind.Mask; return true;
            case Audio: kind = OutputLayerKind.Audio; return true;
            default: kind = default; return false;
        }
    }
}

/// <summary>Reads and writes a <see cref="LayerId"/> as a plain JSON string.</summary>
public sealed class LayerIdJsonConverter : JsonConverter<LayerId>
{
    /// <inheritdoc />
    public override LayerId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetString() ?? string.Empty);

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, LayerId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
