using ChurchPresenter.Models.Editor;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>Registry of Editor shells. Replaces the static catalog.</summary>
public interface IEditorShellCatalog
{
    /// <summary>
    /// Ensures: returns the plugin for <paramref name="kind"/>; Presentation and Theme only.
    /// Ensures: throws <see cref="NotSupportedException"/> for Stage, Props, and Mask (C421); the decision comes from <c>EditorShellCapabilityTable.IsBuilt</c>.
    /// </summary>
    IEditorShellPlugin Resolve(EditorShellKind kind);
}

/// <inheritdoc />
public sealed class EditorShellCatalog : IEditorShellCatalog
{
    private readonly PresentationShellPlugin _presentation;
    private readonly ThemeShellPlugin _theme;

    public EditorShellCatalog(PresentationShellPlugin presentation, ThemeShellPlugin theme)
    {
        _presentation = presentation ?? throw new ArgumentNullException(nameof(presentation));
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
    }

    /// <inheritdoc />
    public IEditorShellPlugin Resolve(EditorShellKind kind)
    {
        if (!EditorShellCapabilityTable.IsBuilt(kind))
            throw new NotSupportedException($"Editor shell '{kind}' is not built (C421).");

        return kind == EditorShellKind.Theme ? _theme : _presentation;
    }
}
