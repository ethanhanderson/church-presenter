using System.Text.Json;
using System.Text.Json.Serialization;

using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.Models.Media;

/// <summary>
/// Default cue settings stored per media asset in the global media library.
/// These values seed each new <see cref="SlideMediaCue"/> when the asset is added to a slide but
/// remain independent of the created cue instance.
/// </summary>
public sealed class MediaCueDefaults
{
    [JsonPropertyName("target")]
    public string Target { get; set; } = "mediaUnderlay";

    [JsonPropertyName("fit")]
    public string Fit { get; set; } = "cover";

    [JsonPropertyName("autoplay")]
    public bool Autoplay { get; set; } = true;

    [JsonPropertyName("loop")]
    public bool Loop { get; set; } = true;

    [JsonPropertyName("muted")]
    public bool Muted { get; set; } = true;

    /// <summary>Optional transition when this asset is cued (catalog display name, not toolbar segment labels).</summary>
    [JsonPropertyName("transition")]
    public SlideTransition? Transition { get; set; }

    /// <summary>
    /// What a Stop-mode take does after the last frame: <c>holdLastFrame</c>, <c>clearAfterLastFrame</c>, or <c>fadeToClear</c>.
    /// Null or an unknown text means <c>holdLastFrame</c> (C737). Read with <see cref="ResolveEndBehavior"/>.
    /// </summary>
    [JsonPropertyName("endBehavior")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EndBehavior { get; set; }

    /// <summary>
    /// <c>foreground</c> media clears on the next take on the linked slide layer; <c>background</c> stays (I160).
    /// Null or an unknown text means <c>background</c>. Read with <see cref="ResolveRole"/>.
    /// </summary>
    [JsonPropertyName("role")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Role { get; set; }

    /// <summary>When true and <see cref="Loop"/> is false, the take plays the next item at the end. At the end the next media row of the playlist takes on the same layer (C737).</summary>
    [JsonPropertyName("playNext")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PlayNext { get; set; }

    /// <summary>Gets the end behavior. Ensures: an unknown or missing text gives <see cref="MediaEndBehavior.HoldLastFrame"/>.</summary>
    public MediaEndBehavior ResolveEndBehavior() =>
        Enum.TryParse(EndBehavior, ignoreCase: true, out MediaEndBehavior parsed) && Enum.IsDefined(parsed)
            ? parsed
            : MediaEndBehavior.HoldLastFrame;

    /// <summary>Gets the role. Ensures: an unknown or missing text gives <see cref="MediaCueRole.Background"/>.</summary>
    public MediaCueRole ResolveRole() =>
        Enum.TryParse(Role, ignoreCase: true, out MediaCueRole parsed) && Enum.IsDefined(parsed)
            ? parsed
            : MediaCueRole.Background;

    /// <summary>Returns a deep copy.</summary>
    public MediaCueDefaults Clone() => new()
    {
        Target = Target,
        Fit = Fit,
        Autoplay = Autoplay,
        Loop = Loop,
        Muted = Muted,
        EndBehavior = EndBehavior,
        Role = Role,
        PlayNext = PlayNext,
        Transition = Transition == null
            ? null
            : new SlideTransition
            {
                Type = Transition.Type,
                Duration = Transition.Duration,
                Easing = Transition.Easing,
                Parameters = Transition.Parameters == null
                    ? null
                    : new Dictionary<string, string>(Transition.Parameters, StringComparer.OrdinalIgnoreCase),
            },
    };
}

/// <summary>
/// A single item in the global media library with per-asset cue defaults and file metadata.
/// </summary>
public sealed class MediaLibraryItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>Absolute or content-root-relative path to the source media file.</summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    /// <summary>Media type: <c>image</c>, <c>video</c>, or <c>audio</c>.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "image";

    [JsonPropertyName("mime")]
    public string? Mime { get; set; }

    [JsonPropertyName("duration")]
    public double? Duration { get; set; }

    [JsonPropertyName("width")]
    public int? Width { get; set; }

    [JsonPropertyName("height")]
    public int? Height { get; set; }

    [JsonPropertyName("addedAt")]
    public string AddedAt { get; set; } = "";

    [JsonPropertyName("cueDefaults")]
    public MediaCueDefaults CueDefaults { get; set; } = new();

    /// <summary>
    /// Optional layer id this item takes live to when the caller names none (I153). Null or absent: the media kind decides.
    /// A layer that is missing, off, or does not accept the content rejects the take; the take never moves (C743).
    /// </summary>
    [JsonPropertyName("destinationLayerId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DestinationLayerId { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>
/// Per-playlist manifest stored as <c>Media/Playlists/&lt;playlistId&gt;/Playlist.json</c>.
/// </summary>
public sealed class MediaPlaylistManifest
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = "";

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }

    [JsonPropertyName("items")]
    public List<MediaLibraryItem> Items { get; set; } = new();
}

/// <summary>
/// Lightweight index entry for a media playlist, stored in <c>Media/Index.json</c>.
/// </summary>
public sealed class MediaPlaylistIndexEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = "";

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }
}

/// <summary>
/// Root index for the global media library stored as <c>Media/Index.json</c>.
/// </summary>
public sealed class MediaLibraryIndex
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("items")]
    public List<MediaLibraryItem> Items { get; set; } = new();

    [JsonPropertyName("playlists")]
    public List<MediaPlaylistIndexEntry> Playlists { get; set; } = new();
}

/// <summary>
/// Result of copying externally referenced media into <c>Media/Files/</c>.
/// </summary>
public sealed class MediaMigrationResult
{
    public int TotalItemsScanned { get; set; }

    public int CopiedIntoManagedStorage { get; set; }

    public int SkippedAlreadyManaged { get; set; }

    public int MissingSourceFiles { get; set; }
}

/// <summary>
/// Health snapshot for media path references (audit and diagnostics).
/// </summary>
public sealed class MediaLinkStatistics
{
    public int TotalItems { get; set; }

    public int ManagedItems { get; set; }

    public int MissingFiles { get; set; }

    public int ExternalPathReferences { get; set; }
}