namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Applies Presentation info fields to a presentation document without rewriting per-slide backgrounds (AUTH-082, AC-024).
/// </summary>
public static class PresentationInfoMutation
{
    /// <summary>
    /// Writes copyright block and presentation default background onto the manifest.
    /// Does not mutate <see cref="PresentationSlide.Background"/> on any slide.
    /// Does not call a network.
    /// </summary>
    public static void Apply(PresentationProject project, PresentationInfoState state)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(state);

        project.Manifest.Copyright = CloneCopyright(state.Copyright);
        project.Manifest.Background = PresentationModelUtilities.DeepClone(state.Background);
        project.Manifest.UpdatedAt = DateTime.UtcNow.ToString("O");
    }

    /// <summary>
    /// Attaches an artwork image to the presentation media inventory and records its id on copyright.
    /// </summary>
    public static string AttachArtwork(PresentationProject project, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        project.Manifest.Media ??= new List<MediaEntry>();
        var id = Guid.NewGuid().ToString("N");
        var extension = Path.GetExtension(sourcePath);
        var entry = new MediaEntry
        {
            Id = id,
            FileName = Path.GetFileName(sourcePath),
            Path = $"media/{id}{extension}",
            SourcePath = sourcePath,
            Type = "image",
            Mime = GuessImageMime(extension),
        };
        project.Manifest.Media.Add(entry);

        project.Manifest.Copyright ??= new PresentationCopyrightInfo();
        project.Manifest.Copyright.ArtworkMediaId = id;
        return id;
    }

    public static PresentationCopyrightInfo? CloneCopyright(PresentationCopyrightInfo? source)
    {
        if (source == null)
            return null;

        var clone = new PresentationCopyrightInfo
        {
            Title = NormalizeOptional(source.Title),
            Authors = NormalizeAuthors(source.Authors, source.Artist, source.Author),
            Artist = NormalizeOptional(source.Artist),
            Author = NormalizeOptional(source.Author),
            Album = NormalizeOptional(source.Album),
            Publisher = NormalizeOptional(source.Publisher),
            CcliNumber = NormalizeOptional(source.CcliNumber),
            Year = NormalizeOptional(source.Year),
            LicenseText = NormalizeOptional(source.LicenseText),
            ShowOnScreen = source.ShowOnScreen,
            ArtworkMediaId = NormalizeOptional(source.ArtworkMediaId),
        };

        if (clone.Authors is { Count: > 0 })
        {
            clone.Artist ??= string.Join(", ", clone.Authors);
            clone.Author ??= clone.Authors[0];
        }

        return HasCopyrightPayload(clone) ? clone : null;
    }

    public static List<string>? ParseAuthors(string? authorsText)
    {
        if (string.IsNullOrWhiteSpace(authorsText))
            return null;

        var authors = authorsText
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        return authors.Count == 0 ? null : authors;
    }

    public static string FormatAuthors(PresentationCopyrightInfo? copyright)
    {
        if (copyright?.Authors is { Count: > 0 })
            return string.Join(", ", copyright.Authors.Where(static author => !string.IsNullOrWhiteSpace(author)));

        return copyright?.Artist
            ?? copyright?.Author
            ?? string.Empty;
    }

    private static List<string>? NormalizeAuthors(List<string>? authors, string? artist, string? author)
    {
        if (authors is { Count: > 0 })
        {
            var cleaned = authors
                .Select(static value => value.Trim())
                .Where(static value => value.Length > 0)
                .ToList();
            return cleaned.Count == 0 ? null : cleaned;
        }

        return ParseAuthors(artist) ?? ParseAuthors(author);
    }

    private static bool HasCopyrightPayload(PresentationCopyrightInfo copyright) =>
        !string.IsNullOrWhiteSpace(copyright.Title)
        || copyright.Authors is { Count: > 0 }
        || !string.IsNullOrWhiteSpace(copyright.Artist)
        || !string.IsNullOrWhiteSpace(copyright.Author)
        || !string.IsNullOrWhiteSpace(copyright.Album)
        || !string.IsNullOrWhiteSpace(copyright.Publisher)
        || !string.IsNullOrWhiteSpace(copyright.CcliNumber)
        || !string.IsNullOrWhiteSpace(copyright.Year)
        || !string.IsNullOrWhiteSpace(copyright.LicenseText)
        || copyright.ShowOnScreen
        || !string.IsNullOrWhiteSpace(copyright.ArtworkMediaId);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? GuessImageMime(string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            _ => null,
        };
}

/// <summary>Draft Presentation info fields applied through <see cref="PresentationInfoMutation"/>.</summary>
public sealed class PresentationInfoState
{
    public PresentationCopyrightInfo? Copyright { get; init; }

    public SlideBackground? Background { get; init; }
}
