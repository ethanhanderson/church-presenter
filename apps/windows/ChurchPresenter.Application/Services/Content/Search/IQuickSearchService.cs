namespace ChurchPresenter.Services.Content.Search;

/// <summary>A Quick Search query. Empty <paramref name="Scopes"/> means all of library, playlist, media, audio, bible.</summary>
public sealed record QuickSearchQuery(string Text, IReadOnlyList<string> Scopes);

/// <summary>One source-tagged hit. <paramref name="Source"/> is the scope literal; <paramref name="Id"/> is a stable id.</summary>
public sealed record QuickSearchHit(string Source, string Id, string Title, string Preview);

/// <summary>
/// Local Quick Search over libraries, playlists, media, audio, and installed Bibles (LIB-024..LIB-027, LIB-040).
/// Ctrl+F opens it; Ctrl+Enter adds the hit to the current playlist. Not registered in DI. Gap: C348.
/// </summary>
public interface IQuickSearchService
{
    /// <summary>
    /// Requires: no network client in the dependency graph (I60).
    /// Ensures: whitespace text returns an empty list; hits are grouped by source in scope order; the index refreshes on
    /// presentation, playlist, and media cue change events; reads only.
    /// </summary>
    Task<IReadOnlyList<QuickSearchHit>> SearchAsync(QuickSearchQuery query, CancellationToken cancellationToken = default);
}
