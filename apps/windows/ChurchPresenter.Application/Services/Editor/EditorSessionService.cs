using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;

namespace ChurchPresenter.Services.Editor;

/// <inheritdoc />
public sealed class EditorSessionService : IEditorSessionService
{
    private PresentationProject? _project;
    private string? _currentPath;
    private bool _isDirty;
    private string? _activeSlideId;
    private readonly List<string> _selectedLayerIds = new();
    private readonly EditorViewportState _viewport = new();

    /// <inheritdoc />
    public PresentationProject? Project => _project;

    /// <inheritdoc />
    public string? CurrentPath => _currentPath;

    /// <inheritdoc />
    public bool IsDirty => _isDirty;

    /// <inheritdoc />
    public string? ActiveSlideId => _activeSlideId;

    /// <inheritdoc />
    public PresentationSlide? ActiveSlide =>
        _project?.Slides.FirstOrDefault(slide =>
            string.Equals(slide.Id, _activeSlideId, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public IReadOnlyList<string> SelectedLayerIds => _selectedLayerIds;

    /// <inheritdoc />
    public EditorInspectorScope InspectorScope =>
        _selectedLayerIds.Count > 0 ? EditorInspectorScope.SlideObject : EditorInspectorScope.Slide;

    /// <inheritdoc />
    public EditorViewportState Viewport => _viewport;

    /// <inheritdoc />
    public event EventHandler? SessionChanged;

    /// <inheritdoc />
    public event EventHandler? SelectionChanged;

    /// <inheritdoc />
    public void Load(PresentationProject project, string path, string? activeSlideId = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _project = project;
        _currentPath = path;
        _isDirty = false;
        _activeSlideId = activeSlideId ?? project.Slides.FirstOrDefault()?.Id;
        _selectedLayerIds.Clear();
        SessionChanged?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Clear()
    {
        _project = null;
        _currentPath = null;
        _isDirty = false;
        _activeSlideId = null;
        _selectedLayerIds.Clear();
        SessionChanged?.Invoke(this, EventArgs.Empty);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void SetDirty(bool dirty)
    {
        if (_isDirty == dirty)
            return;

        _isDirty = dirty;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void SetActiveSlideId(string? slideId, bool clearLayerSelection = true)
    {
        if (string.Equals(_activeSlideId, slideId, StringComparison.OrdinalIgnoreCase))
            return;

        _activeSlideId = slideId;
        if (clearLayerSelection)
            _selectedLayerIds.Clear();

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void SetSelectedLayerIds(IReadOnlyList<string> layerIds)
    {
        // Copy first: callers often pass SelectedLayerIds (this same list).
        var nextIds = layerIds.ToList();
        _selectedLayerIds.Clear();
        foreach (string id in nextIds)
        {
            if (!string.IsNullOrWhiteSpace(id))
                _selectedLayerIds.Add(id);
        }

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void ClearLayerSelection()
    {
        if (_selectedLayerIds.Count == 0)
            return;

        _selectedLayerIds.Clear();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
