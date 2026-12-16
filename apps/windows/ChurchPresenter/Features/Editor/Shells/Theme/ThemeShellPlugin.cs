using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Show.Deck;
using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// Theme shell: the document is a theme projected into a presentation-shaped working project (I143). Load and commit go through
/// <see cref="IThemeDocumentService"/> only. Slide structure edits the working project in memory; nothing is saved until commit.
/// Capabilities: none of Notes, Build, Guides, Show, Save As (no theme file-format change).
/// The members after the interface members are theme-only commands for the theme navigator and menus; the shared core never calls them.
/// The plugin keeps the opened <see cref="ThemeDocument"/> (the saved baseline that <c>CommitAsync</c> needs); the navigator keeps no state (I79).
/// </summary>
public sealed class ThemeShellPlugin : IEditorShellPlugin
{
    private static readonly EditorLeavePrompt ThemeLeavePrompt = new(
        "Unsaved theme changes",
        "Save your theme changes before leaving the Theme Library?",
        "Save",
        "Discard");

    private readonly IThemeDocumentService _themes;
    private readonly IThemeLibraryService _library;
    private readonly IThemeApplicationService _themeApplier;
    private readonly IActivePresentationService _active;
    private readonly IPresentationCommitService _presentationCommit;

    private ThemeDocument? _open;
    private string? _selectedThemeId;

    public ThemeShellPlugin(
        IThemeDocumentService themes,
        IThemeLibraryService library,
        IThemeApplicationService themeApplier,
        IActivePresentationService active,
        IPresentationCommitService presentationCommit)
    {
        _themes = themes ?? throw new ArgumentNullException(nameof(themes));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _themeApplier = themeApplier ?? throw new ArgumentNullException(nameof(themeApplier));
        _active = active ?? throw new ArgumentNullException(nameof(active));
        _presentationCommit = presentationCommit ?? throw new ArgumentNullException(nameof(presentationCommit));
    }

    public EditorShellKind Kind => EditorShellKind.Theme;

    public EditorShellCapabilities Capabilities => EditorShellCapabilityTable.For(Kind);

    public IReadOnlyList<EditorInspectorScope> InspectorScopes { get; } =
        [EditorInspectorScope.Slide, EditorInspectorScope.SlideObject];

    public EditorLeavePrompt LeavePrompt => ThemeLeavePrompt;

    /// <summary>The section maps the theme slide to a slide group (theme roles); the label is the theme slide name.</summary>
    public EditorShellLabels Labels { get; } = new("Maps to slide group", "Group", "Slide name", "Default (fallback)", WideSectionField: true);

    public string EmptyMessage => "Create a theme to edit it here.";

    /// <summary>Ensures: the id of the theme that opens next (the last one opened); null before the first load.</summary>
    public string? SelectedThemeId => _selectedThemeId;

    public object CreateNavigatorContent(EditorWorkspaceViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return new ThemeNavigatorView(this) { DataContext = viewModel };
    }

    public async Task<EditorShellDocument?> LoadAsync(string? requestedKey, CancellationToken cancellationToken)
    {
        string? id = string.IsNullOrWhiteSpace(requestedKey) ? _selectedThemeId : requestedKey.Trim();
        ThemeDocument? document = id == null ? null : await TryOpenAsync(id, cancellationToken).ConfigureAwait(true);
        if (document == null)
        {
            IReadOnlyList<ThemeTemplate> all = await ListThemesAsync(cancellationToken).ConfigureAwait(true);
            if (all.Count == 0)
            {
                _open = null;
                _selectedThemeId = null;
                return null;
            }

            document = await _themes.OpenAsync(all[0].Id, cancellationToken).ConfigureAwait(true);
        }

        return Track(document);
    }

    public async Task<EditorShellDocument> CommitAsync(EditorShellDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ThemeDocument open = await RequireOpenAsync(document.Key, cancellationToken).ConfigureAwait(true);
        ThemeDocument saved = await _themes.CommitAsync(open, document.Project, cancellationToken).ConfigureAwait(true);
        _open = saved;
        _selectedThemeId = saved.ThemeId;
        return document with { Project = saved.Working, IsDirty = false };
    }

    /// <summary>Not supported for a theme: Capabilities has no Save As.</summary>
    public Task<EditorShellDocument?> SaveAsAsync(EditorShellDocument document, CancellationToken cancellationToken) =>
        throw new NotSupportedException("A theme has no Save As.");

    public Task<EditorShellDocument> AddSlideAsync(EditorShellDocument document, string? afterSlideId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationProject project = document.Project;
        PresentationSlide slide = NewBlankSlide(project);
        int afterIndex = afterSlideId == null ? project.Slides.Count - 1 : IndexOf(project, afterSlideId);
        project.Slides.Insert(Math.Clamp(afterIndex + 1, 0, project.Slides.Count), slide);
        return Task.FromResult(document with { SelectedSlideId = slide.Id, IsDirty = true });
    }

    public Task<EditorShellDocument> DuplicateSlideAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationProject project = document.Project;
        int index = RequireIndex(project, slideId);
        PresentationSlide copy = PresentationModelUtilities.CloneSlide(project.Slides[index]);
        RegenerateIds(copy);
        copy.SectionLabel = string.IsNullOrWhiteSpace(copy.SectionLabel) ? "Copy" : $"{copy.SectionLabel} Copy";
        project.Slides.Insert(index + 1, copy);
        return Task.FromResult(document with { SelectedSlideId = copy.Id, IsDirty = true });
    }

    public Task<EditorShellDocument> DeleteSlideAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationProject project = document.Project;
        int index = RequireIndex(project, slideId);
        project.Slides.RemoveAt(index);
        if (project.Slides.Count == 0)
            project.Slides.Add(NewBlankSlide(project));

        string selected = project.Slides[Math.Clamp(index, 0, project.Slides.Count - 1)].Id;
        return Task.FromResult(document with { SelectedSlideId = selected, IsDirty = true });
    }

    public Task<EditorShellDocument> MoveSlideAsync(EditorShellDocument document, string slideId, int delta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationProject project = document.Project;
        int index = RequireIndex(project, slideId);
        PresentationSlide slide = project.Slides[index];
        project.Slides.RemoveAt(index);
        project.Slides.Insert(Math.Clamp(index + delta, 0, project.Slides.Count), slide);
        return Task.FromResult(document with { SelectedSlideId = slide.Id, IsDirty = true });
    }

    /// <summary>Ignores <paramref name="sectionMutation"/>: a theme slide group is its own mapping, so a drag only changes the order.</summary>
    public Task<EditorShellDocument> MoveSlideRelativeAsync(
        EditorShellDocument document,
        string sourceSlideId,
        string anchorSlideId,
        SlidePastePosition position,
        Action<PresentationSlide>? sectionMutation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationProject project = document.Project;
        int sourceIndex = RequireIndex(project, sourceSlideId);
        PresentationSlide slide = project.Slides[sourceIndex];
        project.Slides.RemoveAt(sourceIndex);
        int anchorIndex = RequireIndex(project, anchorSlideId);
        int insertIndex = position == SlidePastePosition.Before ? anchorIndex : anchorIndex + 1;
        project.Slides.Insert(Math.Clamp(insertIndex, 0, project.Slides.Count), slide);
        return Task.FromResult(document with { SelectedSlideId = slide.Id, IsDirty = true });
    }

    /// <summary>Ensures: no effect (a theme slide selection is not shared with Show or Reflow).</summary>
    public void OnSlideSelectionChanged(string? slideId)
    {
    }

    /// <summary>Not supported for a theme: Capabilities has no Show.</summary>
    public Task<bool> ShowLiveAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("A theme cannot be taken live.");

    public bool IsExternalChangeOf(EditorShellDocument document, ContentChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Kind != ContentChangeKind.ThemeChanged
            || string.IsNullOrWhiteSpace(change.SubjectId)
            || string.IsNullOrWhiteSpace(document.Key))
            return false;

        if (string.Equals(change.Source, nameof(ThemeShellPlugin), StringComparison.Ordinal))
            return false;

        // The watcher names a theme change by the file stem (Themes/{id}.json), so the match is exact.
        return string.Equals(Path.GetFileNameWithoutExtension(change.SubjectId), document.Key, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Theme-only commands (theme navigator and menus) ----

    /// <summary>Ensures: lists saved themes for the navigator, sorted by name. Reads only.</summary>
    public async Task<IReadOnlyList<ThemeTemplate>> ListThemesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ThemeTemplate> all = await _library.LoadAsync(cancellationToken).ConfigureAwait(true);
        return all.OrderBy(static theme => theme.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Ensures: creates a theme through the document service and returns its document; the caller loads it.</summary>
    public async Task<EditorShellDocument> CreateThemeAsync(string? aspectRatio, CancellationToken cancellationToken)
    {
        IReadOnlyList<ThemeTemplate> all = await ListThemesAsync(cancellationToken).ConfigureAwait(true);
        ThemeDocument created = await _themes
            .CreateAsync($"Theme {all.Count + 1}", aspectRatio, cancellationToken)
            .ConfigureAwait(true);
        return Track(created);
    }

    /// <summary>Ensures: duplicates the theme through the document service. Requires: the caller flushed pending edits first.</summary>
    public async Task<EditorShellDocument> DuplicateThemeAsync(string themeId, CancellationToken cancellationToken) =>
        Track(await _themes.DuplicateAsync(themeId, cancellationToken).ConfigureAwait(true));

    /// <summary>Ensures: deletes the theme through the document service after the caller confirmed. Presentations that link it keep their copy.</summary>
    public async Task DeleteThemeAsync(string themeId, CancellationToken cancellationToken)
    {
        await _themes.DeleteAsync(themeId, cancellationToken).ConfigureAwait(true);
        if (string.Equals(_selectedThemeId, themeId, StringComparison.OrdinalIgnoreCase))
        {
            _open = null;
            _selectedThemeId = null;
        }
    }

    /// <summary>Ensures: sets Manifest.Title of the working project (maps to the theme name on commit). Marks the document dirty.</summary>
    public EditorShellDocument RenameTheme(EditorShellDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        document.Project.Manifest.Title = name.Trim();
        return document with { IsDirty = true };
    }

    /// <summary>
    /// Requires: <paramref name="aspectRatio"/> is one of the supported ratios.
    /// Ensures: sets Manifest.AspectRatio and SlideSize of the working project (base size from the ratio); marks the document dirty.
    /// </summary>
    public EditorShellDocument SetThemeAspectRatio(EditorShellDocument document, string aspectRatio)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(aspectRatio);
        PresentationProject project = document.Project;
        project.Manifest.AspectRatio = aspectRatio.Trim();
        project.Manifest.SlideSize = PresentationModelUtilities.GetBaseSlideSize(project.Manifest.AspectRatio);
        foreach (PresentationSlide slide in project.Slides)
            PresentationModelUtilities.NormalizeSlide(slide, project.Manifest.SlideSize);

        return document with { IsDirty = true };
    }

    /// <summary>Ensures: sets the Section of the working slide (maps to Roles on commit); a blank section is "Default (fallback)". The slide name stays. Marks the document dirty.</summary>
    public EditorShellDocument MapSlideToGroup(EditorShellDocument document, string slideId, string? section)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationSlide slide = document.Project.Slides[RequireIndex(document.Project, slideId)];
        slide.Section = string.IsNullOrWhiteSpace(section) ? null : PresentationModelUtilities.NormalizeRole(section);
        return document with { SelectedSlideId = slide.Id, IsDirty = true };
    }

    /// <summary>Requires: <paramref name="source"/> is a clone of a presentation slide. Ensures: appends a theme slide built from it and selects it.</summary>
    public EditorShellDocument AddSlideFromPresentationSlide(EditorShellDocument document, PresentationSlide source)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(source);
        ThemeTemplateSlide themed = PresentationModelUtilities.CreateThemeSlideFromSlide(source);
        var slide = new PresentationSlide
        {
            Id = themed.Id,
            Section = ThemeDocumentProjection.ProjectedSection(themed),
            SectionLabel = string.IsNullOrWhiteSpace(themed.Name) ? $"Slide {document.Project.Slides.Count + 1}" : themed.Name,
            LayoutType = themed.LayoutType,
            Background = themed.Background,
            Layers = themed.Layers,
            MediaCues = themed.MediaCues ?? [],
        };
        document.Project.Slides.Add(slide);
        return document with { SelectedSlideId = slide.Id, IsDirty = true };
    }

    /// <summary>Ensures: creates a new theme from the slide through the document service.</summary>
    public async Task<EditorShellDocument> CreateThemeFromSlideAsync(string name, PresentationSlide source, string aspectRatio, CancellationToken cancellationToken) =>
        Track(await _themes.CreateFromSlideAsync(name, source, aspectRatio, cancellationToken).ConfigureAwait(true));

    /// <summary>
    /// Applies the open (committed) theme to the open presentation by slide group, through the presentation commit path.
    /// Requires: the document is not dirty (commit first) and a presentation is open.
    /// Ensures: never dirties the theme library (REQ-EDT-019) and never replaces a live payload (I73).
    /// </summary>
    public async Task ApplyToOpenPresentationAsync(EditorShellDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.IsDirty)
            throw new InvalidOperationException("Save the theme before you apply it.");

        PresentationProject? current = _active.CurrentProject;
        string? presentationPath = _active.CurrentPath ?? current?.SourcePath;
        if (current == null || string.IsNullOrWhiteSpace(presentationPath))
            throw new InvalidOperationException("No presentation is open.");

        ThemeDocument open = await RequireOpenAsync(document.Key, cancellationToken).ConfigureAwait(true);
        PresentationProject working = PresentationModelUtilities.CloneProject(current);
        _themeApplier.ApplyLinkedThemeToPresentation(working, PresentationModelUtilities.CloneTheme(open.Baseline));
        await _presentationCommit
            .CommitAsync(working, presentationPath, _active.SelectedSlideId, cancellationToken)
            .ConfigureAwait(true);
    }

    private EditorShellDocument Track(ThemeDocument document)
    {
        _open = document;
        _selectedThemeId = document.ThemeId;
        return new EditorShellDocument(document.ThemeId, document.Working.SourcePath, document.Working, null, false);
    }

    private async Task<ThemeDocument?> TryOpenAsync(string themeId, CancellationToken cancellationToken)
    {
        try
        {
            return await _themes.OpenAsync(themeId, cancellationToken).ConfigureAwait(true);
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }

    private async Task<ThemeDocument> RequireOpenAsync(string themeId, CancellationToken cancellationToken) =>
        _open != null && string.Equals(_open.ThemeId, themeId, StringComparison.OrdinalIgnoreCase)
            ? _open
            : await _themes.OpenAsync(themeId, cancellationToken).ConfigureAwait(true);

    private static PresentationSlide NewBlankSlide(PresentationProject project)
    {
        PresentationSlide slide = PresentationModelUtilities.CreateSlide("blank", slideSize: project.Manifest.SlideSize);
        slide.Background = new SolidSlideBackground { Color = "#000000" };
        slide.SectionLabel = $"Slide {project.Slides.Count + 1}";
        return slide;
    }

    private static int IndexOf(PresentationProject project, string slideId) =>
        project.Slides.FindIndex(candidate => string.Equals(candidate.Id, slideId, StringComparison.OrdinalIgnoreCase));

    private static int RequireIndex(PresentationProject project, string slideId)
    {
        int index = IndexOf(project, slideId);
        return index >= 0 ? index : throw new KeyNotFoundException($"Slide '{slideId}' does not exist.");
    }

    private static void RegenerateIds(PresentationSlide slide)
    {
        slide.Id = Guid.NewGuid().ToString("N");
        foreach (SlideLayer layer in slide.Layers)
        {
            layer.Id = Guid.NewGuid().ToString("N");
            foreach (var fill in layer.Fills ?? [])
                fill.Id = Guid.NewGuid().ToString("N");
            foreach (var stroke in layer.Strokes ?? [])
                stroke.Id = Guid.NewGuid().ToString("N");
            foreach (var effect in layer.Effects ?? [])
                effect.Id = Guid.NewGuid().ToString("N");
        }

        foreach (var cue in slide.MediaCues)
            cue.Id = Guid.NewGuid().ToString("N");
    }
}
