using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.Models.Content;

/// <summary>
/// Single mapping between <see cref="PlaylistItemKind"/> and the JSON literals in
/// <see cref="PlaylistCatalogItemKinds"/> (LIB-009). Do not repeat these literals elsewhere.
/// <see cref="PlaylistItemKind.ExternalPlanReference"/> has no literal and must never persist (AC-CNT-011).
/// </summary>
public static class PlaylistItemKindLiterals
{
    private static readonly PlaylistItemKind[] Persisted =
    {
        PlaylistItemKind.PresentationReference,
        PlaylistItemKind.MediaReference,
        PlaylistItemKind.Header,
        PlaylistItemKind.Placeholder,
        PlaylistItemKind.Cue,
        PlaylistItemKind.VideoStream,
        PlaylistItemKind.AudioStream,
    };

    /// <summary>The seven kinds that have a JSON literal, in LIB-009 order.</summary>
    public static IReadOnlyList<PlaylistItemKind> PersistedKinds => Persisted;

    /// <summary>Returns the JSON literal for <paramref name="kind"/>. Throws for a kind that must not persist.</summary>
    public static string ToLiteral(PlaylistItemKind kind) => kind switch
    {
        PlaylistItemKind.PresentationReference => PlaylistCatalogItemKinds.Presentation,
        PlaylistItemKind.MediaReference => PlaylistCatalogItemKinds.Media,
        PlaylistItemKind.Header => PlaylistCatalogItemKinds.Header,
        PlaylistItemKind.Placeholder => PlaylistCatalogItemKinds.Placeholder,
        PlaylistItemKind.Cue => PlaylistCatalogItemKinds.Cue,
        PlaylistItemKind.VideoStream => PlaylistCatalogItemKinds.VideoStream,
        PlaylistItemKind.AudioStream => PlaylistCatalogItemKinds.AudioStream,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind has no catalog literal."),
    };

    /// <summary>
    /// Parses a JSON literal, ignoring case and surrounding white space.
    /// A missing or unknown literal reads as <see cref="PlaylistItemKind.PresentationReference"/> so old catalogs load.
    /// Ensures (target, package import path): an unknown literal or <c>externalPlan</c> fails closed before any write; a missing
    /// literal migrates to presentation only when the row has a <c>path</c> (cpplaylist REQ-003, REQ-013). The lenient rule
    /// stays for the local catalog. See I54. Gap: C314.
    /// </summary>
    public static PlaylistItemKind Parse(string? literal)
    {
        var text = literal?.Trim();
        foreach (var kind in Persisted)
        {
            if (string.Equals(ToLiteral(kind), text, StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        return PlaylistItemKind.PresentationReference;
    }
}
