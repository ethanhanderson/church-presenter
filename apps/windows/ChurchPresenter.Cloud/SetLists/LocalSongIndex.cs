using System.Text.Json;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.SetLists;

/// <summary>A title match: the first candidate by match order and the number of distinct candidates.</summary>
internal sealed record TitleMatch(PresentationRefDto Ref, int Count);

/// <summary>
/// Finds local presentations for songs. Reads the live <see cref="ICatalogService.Catalog"/> on each call (a reload replaces it) and
/// reads a presentation manifest id once per path.
/// </summary>
internal sealed class LocalSongIndex
{
    private readonly ICatalogService _catalog;
    private readonly IContentDirectoryService _paths;
    private readonly string _libraryId;
    private readonly Dictionary<string, string?> _idByPath = new(StringComparer.OrdinalIgnoreCase);

    public LocalSongIndex(ICatalogService catalog, IContentDirectoryService paths, string libraryId)
    {
        _catalog = catalog;
        _paths = paths;
        _libraryId = libraryId;
    }

    /// <summary>Finds the catalog entry whose manifest id equals <paramref name="presentationId"/>. Null when none exists.</summary>
    public PresentationRefDto? FindById(string presentationId) =>
        OrderedLibraries()
            .SelectMany(l => l.Presentations)
            .FirstOrDefault(r => string.Equals(ManifestId(r.Path), presentationId, StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds entries titled <paramref name="title"/> (trimmed, case-insensitive): the target library first, then the others by name (ordinal).</summary>
    public TitleMatch? FindByTitle(string title)
    {
        var wanted = title.Trim();
        var candidates = OrderedLibraries()
            .SelectMany(l => l.Presentations)
            .Where(r => string.Equals(r.Title?.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(r => NormalizePath(r.Path), StringComparer.OrdinalIgnoreCase)
            .ToList();
        return candidates.Count == 0 ? null : new TitleMatch(candidates[0], candidates.Count);
    }

    private IEnumerable<LibraryDto> OrderedLibraries()
    {
        var libraries = _catalog.Catalog.Libraries;
        var target = libraries.Where(l => string.Equals(l.Id, _libraryId, StringComparison.OrdinalIgnoreCase));
        var others = libraries
            .Where(l => !string.Equals(l.Id, _libraryId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.Name, StringComparer.Ordinal);
        return target.Concat(others);
    }

    private string? ManifestId(string path)
    {
        var key = NormalizePath(path);
        if (!_idByPath.TryGetValue(key, out var id))
        {
            id = ReadManifestId(path);
            _idByPath[key] = id;
        }

        return id;
    }

    private string? ReadManifestId(string path)
    {
        try
        {
            var manifest = Path.Combine(_paths.ResolvePresentationPath(path), "manifest.json");
            if (!File.Exists(manifest))
                return null;
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            return document.RootElement.TryGetProperty("presentationId", out var id) ? id.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string NormalizePath(string path) => path.Replace('\\', '/');
}
