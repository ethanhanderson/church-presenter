using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Import;

/// <summary>
/// Native output of one importer before commit. Holds only ChurchPresenter models (I90). Nothing is on disk yet.
/// </summary>
/// <param name="Presentations">New presentations with new ids; provenance set per <see cref="ImportProvenance"/>.</param>
/// <param name="MediaFiles">Extracted or referenced media binaries to copy or reference on commit (IMP-008).</param>
/// <param name="Playlist">Playlist built from a playlist package, or null.</param>
public sealed record ImportedDocumentSet(
    IReadOnlyList<PresentationProject> Presentations,
    IReadOnlyList<ImportedMediaFile> MediaFiles,
    ImportedPlaylist? Playlist);

/// <summary>
/// One media binary found by an importer. Sha256 dedupes copies across occurrences (I §9 PP playlists).
/// SourcePath is a full path under the extract root, or the original referenced path.
/// IsMissing: the referenced file was not found; the asset imports as missing and the presentation still commits (IMP-027).
/// </summary>
public sealed record ImportedMediaFile(string SourcePath, string? Sha256, long Bytes, bool IsMissing);

/// <summary>Playlist mapped from a foreign playlist (IMP-028, I §9).</summary>
public sealed record ImportedPlaylist(string Name, IReadOnlyList<ImportedPlaylistItem> Items);

/// <summary>
/// One playlist row. <see cref="ItemKind"/> uses the native literals: <c>presentation</c>, <c>header</c>, <c>placeholder</c>, <c>media</c>.
/// Two occurrences of one song are two items (I §9). Unknown kinds become <c>placeholder</c> with <see cref="SkipReason"/>.
/// </summary>
public sealed record ImportedPlaylistItem(string ItemKind, int? PresentationIndex, string? Title, string? SkipReason);
