using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Themes;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IThemeResolutionService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeThemeResolutionService : IThemeResolutionService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    /// <summary>When true, a call to a method without a handler throws, like a strict mock.</summary>
    public bool Strict { get; init; }

    public Func<PresentationProject?, PresentationSlide?, string?, ThemeResolutionResult>? ResolveThemeSlideHandler { get; set; }

    public List<(PresentationProject? Project, PresentationSlide? Slide, string? ThemeVariantId)> ResolveThemeSlideCalls { get; } = [];

    public ThemeResolutionResult ResolveThemeSlide(PresentationProject? project, PresentationSlide? slide, string? themeVariantId = null)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ResolveThemeSlide));
            ResolveThemeSlideCalls.Add((project, slide, themeVariantId));
        }

        if (Strict && ResolveThemeSlideHandler is null)
            throw new InvalidOperationException("Strict fake: ResolveThemeSlide has no handler.");

        return ResolveThemeSlideHandler is { } handler ? handler(project, slide, themeVariantId) : default!;
    }

    public Func<PresentationThemeBinding?, ThemeTemplate?, ThemeSourceUpdateState>? GetSourceUpdateStateHandler { get; set; }

    public List<(PresentationThemeBinding? Binding, ThemeTemplate? SourceTheme)> GetSourceUpdateStateCalls { get; } = [];

    public ThemeSourceUpdateState GetSourceUpdateState(PresentationThemeBinding? binding, ThemeTemplate? sourceTheme)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetSourceUpdateState));
            GetSourceUpdateStateCalls.Add((binding, sourceTheme));
        }

        if (Strict && GetSourceUpdateStateHandler is null)
            throw new InvalidOperationException("Strict fake: GetSourceUpdateState has no handler.");

        return GetSourceUpdateStateHandler is { } handler ? handler(binding, sourceTheme) : default!;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            ResolveThemeSlideCalls.Clear();
            GetSourceUpdateStateCalls.Clear();
        }
    }
}
