namespace ChurchPresenter.Services.Themes;

/// <summary>
/// An open theme: the saved baseline and the working projection that the shared Editor edits.
/// Ensures: <see cref="Working"/> equals <c>ThemeDocumentProjection.ToWorkingProject(Baseline)</c> when opened or committed.
/// </summary>
public sealed record ThemeDocument(string ThemeId, ThemeTemplate Baseline, PresentationProject Working);

/// <summary>
/// The only writer of theme bytes from the Editor (I143). The Theme shell calls this and never calls the library service to write.
/// Contracts for all members: holds no live dispatch reference and never takes, clears, or replaces a live payload (I73);
/// the theme pseudo path never reaches a path service (I143). Change events come from the content watcher (C432), not from this service.
/// </summary>
public interface IThemeDocumentService
{
    /// <summary>
    /// Requires: <paramref name="themeId"/> names a saved theme.
    /// Ensures: loads through the library service and returns the baseline with its working projection.
    /// Ensures: throws <see cref="KeyNotFoundException"/> when the theme does not exist.
    /// </summary>
    Task<ThemeDocument> OpenAsync(string themeId, CancellationToken cancellationToken);

    /// <summary>
    /// Requires: <paramref name="working"/> is the edited working project of <paramref name="document"/>.
    /// Ensures: applies <c>ThemeDocumentProjection.ApplyBack</c>, then saves the theme once through the library service.
    /// Ensures: returns the saved, normalized theme as the new baseline with a fresh working projection.
    /// Ensures: on any failure it throws, so the caller stays dirty.
    /// </summary>
    Task<ThemeDocument> CommitAsync(ThemeDocument document, PresentationProject working, CancellationToken cancellationToken);

    /// <summary>
    /// Ensures: creates and saves a theme named <paramref name="name"/> (default name when blank) with one blank slide
    /// and the base size of <paramref name="aspectRatio"/> (16:9 when blank).
    /// </summary>
    Task<ThemeDocument> CreateAsync(string? name, string? aspectRatio, CancellationToken cancellationToken);

    /// <summary>
    /// Requires: <paramref name="themeId"/> names a saved theme.
    /// Ensures: saves a copy with new theme and slide ids and the name "{name} Copy"; the source is unchanged.
    /// </summary>
    Task<ThemeDocument> DuplicateAsync(string themeId, CancellationToken cancellationToken);

    /// <summary>
    /// Requires: <paramref name="slide"/> is a presentation slide; the caller passes a clone.
    /// Ensures: saves a new theme built from the slide (<c>PresentationModelUtilities.CreateThemeFromSlide</c>); the slide is unchanged.
    /// </summary>
    Task<ThemeDocument> CreateFromSlideAsync(string name, PresentationSlide slide, string aspectRatio, CancellationToken cancellationToken);

    /// <summary>
    /// Ensures: removes the theme through <see cref="IThemeLibraryService.DeleteThemeAsync"/>.
    /// Ensures: presentations that link the theme keep their embedded copy; no presentation is written.
    /// </summary>
    Task DeleteAsync(string themeId, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class ThemeDocumentService : IThemeDocumentService
{
    private const string DefaultThemeName = "New Theme";
    private const string DefaultAspectRatio = "16:9";

    private readonly IThemeLibraryService _library;

    /// <summary>Creates the service over the theme library.</summary>
    public ThemeDocumentService(IThemeLibraryService library)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
    }

    /// <inheritdoc />
    public async Task<ThemeDocument> OpenAsync(string themeId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeId);
        ThemeTemplate theme = await LoadRequiredAsync(themeId.Trim(), cancellationToken).ConfigureAwait(false);
        return ToDocument(theme);
    }

    /// <inheritdoc />
    public Task<ThemeDocument> CommitAsync(ThemeDocument document, PresentationProject working, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(working);
        ThemeTemplate theme = ThemeDocumentProjection.ApplyBack(document.Baseline, working);
        return SaveAndReloadAsync(theme, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ThemeDocument> CreateAsync(string? name, string? aspectRatio, CancellationToken cancellationToken)
    {
        string ratio = string.IsNullOrWhiteSpace(aspectRatio) ? DefaultAspectRatio : aspectRatio.Trim();
        var theme = new ThemeTemplate
        {
            Id = NewId(),
            Name = string.IsNullOrWhiteSpace(name) ? DefaultThemeName : name.Trim(),
            AspectRatio = ratio,
            BaseSize = PresentationModelUtilities.GetBaseSlideSize(ratio),
            Slides =
            {
                new ThemeTemplateSlide
                {
                    Id = NewId(),
                    Name = "Default",
                    Background = new SolidSlideBackground { Color = "#000000" },
                },
            },
        };

        return SaveAndReloadAsync(theme, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ThemeDocument> DuplicateAsync(string themeId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeId);
        ThemeTemplate source = await LoadRequiredAsync(themeId.Trim(), cancellationToken).ConfigureAwait(false);
        ThemeTemplate copy = PresentationModelUtilities.CloneTheme(source);
        copy.Id = NewId();
        copy.Name = $"{source.Name} Copy";
        copy.CreatedAt = null;
        copy.UpdatedAt = null;
        copy.Version = null;
        foreach (ThemeTemplateSlide slide in copy.Slides)
            slide.Id = NewId();

        return await SaveAndReloadAsync(copy, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<ThemeDocument> CreateFromSlideAsync(string name, PresentationSlide slide, string aspectRatio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ThemeTemplate theme = PresentationModelUtilities.CreateThemeFromSlide(name, slide, aspectRatio);
        return SaveAndReloadAsync(theme, cancellationToken);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string themeId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeId);
        return _library.DeleteThemeAsync(themeId.Trim(), cancellationToken);
    }

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static ThemeDocument ToDocument(ThemeTemplate theme) =>
        new(theme.Id, theme, ThemeDocumentProjection.ToWorkingProject(theme));

    private async Task<ThemeTemplate> LoadRequiredAsync(string themeId, CancellationToken cancellationToken) =>
        await _library.LoadThemeAsync(themeId, cancellationToken).ConfigureAwait(false)
        ?? throw new KeyNotFoundException($"Theme '{themeId}' does not exist.");

    /// <summary>Saves once, then reads the saved theme back so the baseline carries the library's normalized form.</summary>
    private async Task<ThemeDocument> SaveAndReloadAsync(ThemeTemplate theme, CancellationToken cancellationToken)
    {
        await _library.SaveThemeAsync(theme, cancellationToken).ConfigureAwait(false);
        return ToDocument(await LoadRequiredAsync(theme.Id.Trim(), cancellationToken).ConfigureAwait(false));
    }
}
