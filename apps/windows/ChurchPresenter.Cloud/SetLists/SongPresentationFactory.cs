using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.Cloud.SetLists;

/// <summary>
/// Creates a presentation from song lyrics through the normal creation path (<see cref="ILocalCollectionService.CreatePresentationAsync"/>:
/// unique sanitized folder, library entry), then fills it with lyric slides. Not in DI. Gap: C714.
/// </summary>
public sealed class SongPresentationFactory : ISongPresentationFactory
{
    private readonly ILocalCollectionService _collection;
    private readonly ICatalogService _catalog;
    private readonly IPresentationProjectService _projects;

    public SongPresentationFactory(ILocalCollectionService collection, ICatalogService catalog, IPresentationProjectService projects)
    {
        _collection = collection;
        _catalog = catalog;
        _projects = projects;
    }

    public async Task<string> CreateFromLyricsAsync(ExternalSetSong song, string libraryId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        await _catalog.LoadAsync().ConfigureAwait(false);
        if (!_catalog.Catalog.Libraries.Any(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("The library does not exist.", nameof(libraryId));

        var title = string.IsNullOrWhiteSpace(song.Title) ? "Untitled song" : song.Title.Trim();
        var created = await _collection.CreatePresentationAsync(title, libraryId, null, null, null, cancellationToken: cancellationToken).ConfigureAwait(false);

        var project = _projects.Open(created.LocalPath);
        FillSlides(project, song);
        _projects.Save(project, created.LocalPath);
        return project.Manifest.PresentationId;
    }

    private static void FillSlides(PresentationProject project, ExternalSetSong song)
    {
        var lyricSlides = LyricsSlideParser.Parse(song.Lyrics);
        if (lyricSlides.Count == 0)
            return;

        var size = project.Manifest.SlideSize;
        project.Slides = lyricSlides
            .Select(s => PresentationModelUtilities.CreateSlide("lyrics", string.Join('\n', s.Lines), s.Section, null, s.SectionIndex, size))
            .ToList();
        project.Arrangement = PresentationModelUtilities.CreateArrangement(project.Slides);
        AddNamedArrangement(project.Arrangement, song.ArrangementName);
    }

    private static void AddNamedArrangement(PresentationArrangement arrangement, string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || arrangement.Sections.Count == 0)
            return;

        var named = new NamedArrangement
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name.Trim(),
            Groups = arrangement.Sections.Select(g => new ArrangementGroupRef { SectionGroupId = g.Id }).ToList(),
        };
        arrangement.Arrangements.Add(named);
        arrangement.ActiveArrangementId = named.Id;
    }
}
