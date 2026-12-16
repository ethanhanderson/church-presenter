namespace ChurchPresenter.Services.Themes;

/// <summary>
/// Pure projection of a <see cref="ThemeTemplate"/> into a <see cref="PresentationProject"/>-shaped working document and back.
/// The shared Editor session, mutation service, canvas, and inspector run on the working document unchanged (I143).
/// No I/O, no clock, no random ids: the same input always gives the same output, so "unchanged" can be checked.
/// "Lossless" means relative to the theme after <c>PresentationModelUtilities.NormalizeTheme</c>.
/// </summary>
public static class ThemeDocumentProjection
{
    /// <summary>Prefix of the pseudo path that names a theme in the Editor session. It is never a file path (I143).</summary>
    public const string PseudoPathPrefix = "theme:";

    /// <summary>
    /// Requires: <paramref name="themeId"/> is not blank.
    /// Ensures: returns <c>theme:{themeId}</c> with the id trimmed.
    /// </summary>
    public static string PseudoPath(string themeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeId);
        return PseudoPathPrefix + themeId.Trim();
    }

    /// <summary>
    /// Ensures: true and the trimmed id when <paramref name="path"/> starts with the prefix (ordinal) and holds an id.
    /// Ensures: false for a null, blank, or real file path. Never touches the file system.
    /// </summary>
    public static bool TryParsePseudoPath(string? path, out string themeId)
    {
        themeId = string.Empty;
        if (path is null || !path.StartsWith(PseudoPathPrefix, StringComparison.Ordinal))
            return false;

        string id = path[PseudoPathPrefix.Length..].Trim();
        if (id.Length == 0)
            return false;

        themeId = id;
        return true;
    }

    /// <summary>
    /// Section that <see cref="ToWorkingProject"/> shows for a theme slide: the first non-blank of Roles[0] and LayoutType, normalized;
    /// otherwise the empty string. Ensures: pure and deterministic.
    /// </summary>
    public static string ProjectedSection(ThemeTemplateSlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        string first = FirstNonBlank(slide.Roles?.FirstOrDefault(), slide.LayoutType);
        return first.Length == 0 ? string.Empty : PresentationModelUtilities.NormalizeRole(first);
    }

    /// <summary>
    /// Requires: <paramref name="theme"/> is not null. Works on a clone; never mutates <paramref name="theme"/>.
    /// Ensures: Manifest.PresentationId = theme id, Title = theme name, AspectRatio = theme aspect ratio, SlideSize = theme base size,
    /// SourcePath = the pseudo path; ThemeId, ThemeBinding, Copyright, Media, Fonts, and EmbeddedThemes are empty.
    /// Ensures: one working slide per theme slide, in order, with the same id; Section = <see cref="ProjectedSection"/>;
    /// SectionLabel = slide name; LayoutType, Background, Layers (deep clones), and MediaCues are copied.
    /// Ensures: slide-only data (notes, actions, hot key, build steps, text blocks, theme binding) is empty.
    /// Ensures: a theme with no slides gets exactly one blank working slide with id "default", name "Default", and a solid black background.
    /// Ensures: Arrangement is empty.
    /// </summary>
    public static PresentationProject ToWorkingProject(ThemeTemplate theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ThemeTemplate copy = PresentationModelUtilities.CloneTheme(theme);
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest
            {
                PresentationId = copy.Id,
                Title = copy.Name,
                AspectRatio = copy.AspectRatio,
                SlideSize = new SlideSizeDto { Width = copy.BaseSize.Width, Height = copy.BaseSize.Height },
            },
            SourcePath = PseudoPath(copy.Id),
        };

        foreach (ThemeTemplateSlide slide in copy.Slides)
            project.Slides.Add(ToWorkingSlide(slide));

        if (project.Slides.Count == 0)
            project.Slides.Add(CreateDefaultWorkingSlide());

        return project;
    }

    /// <summary>
    /// Requires: <paramref name="baseline"/> is the theme as saved (after NormalizeTheme); <paramref name="working"/> came from <see cref="ToWorkingProject"/> and was edited by the Editor.
    /// Ensures: returns a new theme; neither argument is mutated.
    /// Ensures: theme-level fields with no working-document home (Id, CreatedAt, UpdatedAt, Version, Description, Folder, Author, Tags,
    /// SupportedAspectRatios, RoleAliases, StyleTokens, ExtensionData) are copied from the baseline verbatim.
    /// Name = Manifest.Title (baseline name when blank). AspectRatio and BaseSize come from Manifest.AspectRatio and Manifest.SlideSize (baseline when missing).
    /// Ensures: the round trip <c>ApplyBack(t, ToWorkingProject(t))</c> equals <c>t</c> by serialized JSON for every theme field.
    /// Ensures: slides follow the working order; a baseline slide absent from the working document is deleted; a working slide absent from the baseline
    /// becomes a new theme slide with Name = SectionLabel, RoleAliases empty, and no ExtensionData.
    /// Ensures: per-slide fields with no working home (RoleAliases, LegacyTextLayers, ExtensionData) are copied from the baseline slide with the same id.
    /// Ensures: when a slide's Section equals <see cref="ProjectedSection"/> of its baseline slide, Roles and LayoutType stay the baseline values verbatim
    /// (a multi-role slide survives); only an edited Section sets Roles = [normalized section]. A blank edited Section keeps the baseline Roles, or [body] for a new slide.
    /// Ensures: a text layer with no TextBinding gets one: Role = first role of the slide, FallbackIndex = text-layer order, PlaceholderText = content. An existing binding is kept.
    /// A layer that was already unbound in the baseline slide stays unbound, so the round trip stays the identity (I143).
    /// Ensures: a slide whose working layers are empty writes no LegacyTextLayers, so normalization cannot bring deleted layers back.
    /// Ensures: slide-only data in the working slide is dropped. The default slide of an empty baseline is written back as one blank slide named "Default".
    /// Ensures: the result is unchanged by NormalizeTheme (idempotent).
    /// </summary>
    public static ThemeTemplate ApplyBack(ThemeTemplate baseline, PresentationProject working)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(working);
        ThemeTemplate baselineCopy = PresentationModelUtilities.CloneTheme(baseline);
        PresentationProject workingCopy = PresentationModelUtilities.CloneProject(working);

        ThemeTemplate result = baselineCopy;
        ApplyManifest(result, workingCopy.Manifest);
        var baselineSlides = IndexById(baselineCopy.Slides);
        result.Slides = workingCopy.Slides
            .Select(slide => ToThemeSlide(slide, baselineSlides.GetValueOrDefault(slide.Id)))
            .ToList();
        PresentationModelUtilities.NormalizeTheme(result);
        return result;
    }

    private const string DefaultSlideId = "default";
    private const string DefaultSlideName = "Default";
    private const string BodyRole = "body";

    private static string FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;

    private static Dictionary<string, ThemeTemplateSlide> IndexById(IEnumerable<ThemeTemplateSlide> slides)
    {
        var index = new Dictionary<string, ThemeTemplateSlide>(StringComparer.Ordinal);
        foreach (ThemeTemplateSlide slide in slides)
            index.TryAdd(slide.Id, slide);
        return index;
    }

    private static PresentationSlide ToWorkingSlide(ThemeTemplateSlide slide) => new()
    {
        Id = slide.Id,
        Section = ProjectedSection(slide),
        SectionLabel = slide.Name,
        LayoutType = slide.LayoutType,
        Background = slide.Background,
        Layers = slide.Layers ?? [],
        MediaCues = slide.MediaCues ?? [],
    };

    private static PresentationSlide CreateDefaultWorkingSlide() => new()
    {
        Id = DefaultSlideId,
        Section = string.Empty,
        SectionLabel = DefaultSlideName,
        Background = new SolidSlideBackground { Color = "#000000" },
    };

    private static void ApplyManifest(ThemeTemplate result, PresentationManifest? manifest)
    {
        if (manifest is null)
            return;

        if (!string.IsNullOrWhiteSpace(manifest.Title))
            result.Name = manifest.Title;
        if (!string.IsNullOrWhiteSpace(manifest.AspectRatio))
            result.AspectRatio = manifest.AspectRatio;
        if (manifest.SlideSize is { Width: > 0, Height: > 0 } size)
            result.BaseSize = new SlideSizeDto { Width = size.Width, Height = size.Height };
    }

    private static ThemeTemplateSlide ToThemeSlide(PresentationSlide working, ThemeTemplateSlide? baseline)
    {
        var slide = new ThemeTemplateSlide
        {
            Id = working.Id,
            Name = working.SectionLabel,
            Background = working.Background,
            Layers = working.Layers ?? [],
            MediaCues = working.MediaCues ?? [],
            RoleAliases = baseline?.RoleAliases ?? [],
            // Normalization rebuilds layers from legacy text layers when a slide has none,
            // so a slide the user emptied must not carry them, or the deleted layers return.
            LegacyTextLayers = working.Layers is { Count: > 0 } ? baseline?.LegacyTextLayers : null,
            ExtensionData = baseline?.ExtensionData,
        };

        ApplyRolesAndLayout(slide, working, baseline);
        BindUnboundTextLayers(slide, baseline);
        return slide;
    }

    private static void ApplyRolesAndLayout(ThemeTemplateSlide slide, PresentationSlide working, ThemeTemplateSlide? baseline)
    {
        string section = working.Section?.Trim() ?? string.Empty;
        bool unchanged = baseline is not null
            && string.Equals(working.Section ?? string.Empty, ProjectedSection(baseline), StringComparison.Ordinal);
        if (unchanged)
        {
            slide.Roles = baseline!.Roles;
            slide.LayoutType = baseline.LayoutType;
            return;
        }

        slide.LayoutType = working.LayoutType;
        if (section.Length > 0)
            slide.Roles = [PresentationModelUtilities.NormalizeRole(section)];
        else
            slide.Roles = baseline?.Roles ?? [BodyRole];
    }

    /// <summary>
    /// Gives a text layer a binding when it has none. A layer that the baseline already holds without a binding stays
    /// unbound, so that the round trip stays the identity for such a theme.
    /// </summary>
    private static void BindUnboundTextLayers(ThemeTemplateSlide slide, ThemeTemplateSlide? baseline)
    {
        HashSet<string> knownUnbound = baseline is null
            ? []
            : baseline.Layers.OfType<TextLayer>().Where(static layer => layer.TextBinding is null)
                .Select(static layer => layer.Id).ToHashSet(StringComparer.Ordinal);
        string role = PresentationModelUtilities.NormalizeRole(slide.Roles.FirstOrDefault());
        List<TextLayer> textLayers = slide.Layers.OfType<TextLayer>().ToList();
        for (int index = 0; index < textLayers.Count; index++)
        {
            TextLayer layer = textLayers[index];
            if (layer.TextBinding is not null || knownUnbound.Contains(layer.Id))
                continue;

            layer.TextBinding = new ThemeTextBinding
            {
                Role = role,
                FallbackIndex = index,
                PlaceholderText = layer.Content,
            };
        }
    }
}
