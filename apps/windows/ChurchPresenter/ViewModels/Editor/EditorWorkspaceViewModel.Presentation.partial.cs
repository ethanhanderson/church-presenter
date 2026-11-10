using ChurchPresenter.Features.Editor.Dialogs;
using ChurchPresenter.Features.Show.Transitions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    public string PresentationSizeCaption
    {
        get
        {
            if (Project == null)
                return string.Empty;

            SlideSizeDto size = PresentationModelUtilities.GetBaseSlideSize(
                Project.Manifest.AspectRatio,
                Project.Manifest.SlideSize);
            return $"{size.Width} x {size.Height}";
        }
    }

    public string PresentationDefaultTransitionCaption
    {
        get
        {
            var transition = Project?.Arrangement.DefaultTransition;
            if (transition == null || string.IsNullOrWhiteSpace(transition.Type))
                return "Show default";

            var label = MediaCueTransitionFormatter.FormatLabel(transition);
            return string.IsNullOrWhiteSpace(label) ? "Custom" : label;
        }
    }

    public bool SelectedSlideInheritsBackground => SelectedSlide?.Background == null;

    public bool HasSlideBackgroundOverride => SelectedSlide?.Background != null;

    public bool CanAddSlideBackground => HasSelectedSlide && SelectedSlide?.Background == null;

    public string SelectedSlideBackgroundColor
    {
        get => CurrentSlideBackgroundColor();
        set => WriteSlideBackgroundColor(value, preserveOpacity: true);
    }

    public double SelectedSlideBackgroundOpacity
    {
        get => ReadSlideBackgroundOpacity(CurrentSlideBackgroundColor());
        set => WriteSlideBackgroundColor(CurrentSlideBackgroundColor(), preserveOpacity: false, opacity: value);
    }

    public bool SelectedSlideBackgroundVisible
    {
        get => SelectedSlide?.Background is not TransparentSlideBackground;
        set
        {
            if (SelectedSlide?.Background == null || SelectedSlideBackgroundVisible == value)
                return;

            string color = CurrentSlideBackgroundColor();
            CommitSlideMutation(slide => slide.Background = value
                ? new SolidSlideBackground { Color = color }
                : new TransparentSlideBackground { Color = color });
            if (!_interactiveGeometryPreview)
                NotifySlideBackgroundProperties();
        }
    }

    public void AddSlideBackground()
    {
        if (!CanAddSlideBackground)
            return;

        CommitSlideMutation(slide => slide.Background = new SolidSlideBackground { Color = "#000000" });
        NotifySlideBackgroundProperties();
        SelectSlideBackgroundRow();
    }

    public void RemoveSlideBackground()
    {
        if (SelectedSlide?.Background == null)
            return;

        CommitSlideMutation(slide => slide.Background = null);
        ClearSlideBackgroundRowSelection();
        NotifySlideBackgroundProperties();
    }

    public void ApplySlideSize(SlideSizeDto size)
    {
        if (Project == null || size.Width <= 0 || size.Height <= 0)
            return;

        Project.Manifest.SlideSize = new SlideSizeDto { Width = size.Width, Height = size.Height };
        Project.Manifest.AspectRatio = PresentationSizeChoices.FormatAspectRatio(size.Width, size.Height);
        foreach (PresentationSlide slide in Project.Slides)
            PresentationModelUtilities.NormalizeSlide(slide, Project.Manifest.SlideSize);

        PresentationModelUtilities.ReconcileArrangement(Project);
        RefreshSlidesCollection();
        OnPropertyChanged(nameof(ProjectPreview));
        OnPropertyChanged(nameof(SelectedSlidePreview));
        OnPropertyChanged(nameof(PresentationAspectRatio));
        OnPropertyChanged(nameof(PresentationSizeCaption));
        InvalidateCanvasScene();
        RefreshCommittedSlideThumbnails(SelectedSlide);
        MarkDirty($"Updated slide size to {size.Width}×{size.Height}");
    }

    public void SetPresentationDefaultTheme(string themeId)
    {
        if (Project == null || string.IsNullOrWhiteSpace(themeId))
            return;

        ThemeTemplate? theme = AvailableThemes.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, themeId, StringComparison.OrdinalIgnoreCase));
        if (theme == null)
            return;

        _themeApplier.ApplyLinkedThemeToPresentation(Project, theme);
        RefreshThemeState();
        MarkDirty($"Set default theme to {theme.Name}");
    }

    public void SetPresentationDefaultTransition(SlideTransition? transition)
    {
        if (Project == null)
            return;

        Project.Arrangement.DefaultTransition = transition == null
            ? null
            : TransitionStorageNormalizer.NormalizeForStorage(transition) ?? transition;
        OnPropertyChanged(nameof(PresentationDefaultTransitionCaption));
        OnPropertyChanged(nameof(SelectedSlideTransitionLabel));
        MarkDirty(transition == null ? "Cleared presentation default transition" : "Updated presentation default transition");
    }

    public async Task PromptPresentationDefaultTransitionAsync(XamlRoot xamlRoot)
    {
        if (Project == null)
            return;

        var picker = new TransitionPickerDialogContent();
        picker.Initialize(null, Project.Arrangement.DefaultTransition == null
            ? null
            : PresentationModelUtilities.DeepClone(Project.Arrangement.DefaultTransition));

        var dialog = new ContentDialog
        {
            Title = "Presentation Default Transition",
            PrimaryButtonText = "Apply",
            SecondaryButtonText = "Clear",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
            Content = picker,
        };

        ContentDialogResult result = await dialog.ShowAsync();
        switch (result)
        {
            case ContentDialogResult.Primary:
                SetPresentationDefaultTransition(picker.BuildTransition());
                break;
            case ContentDialogResult.Secondary:
                SetPresentationDefaultTransition(null);
                break;
        }
    }

    public async Task<bool> ShowPresentationInfoAsync(FrameworkElement owner)
    {
        if (Project == null)
            return false;

        var dialog = PresentationInfoDialog.Create(Project, owner);
        ContentDialogResult result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary || dialog.Result == null)
            return false;

        PresentationInfoDialog.Commit(Project, dialog.Result, dialog.PendingArtworkPath);
        OnPropertyChanged(nameof(ProjectPreview));
        OnPropertyChanged(nameof(SelectedSlidePreview));
        InvalidateCanvasScene();
        RefreshSlideCardThumbnails("presentation-info");
        MarkDirty("Updated presentation info");
        return true;
    }

    public async Task RenamePresentationFromTitleAsync(string newTitle)
    {
        var trimmed = newTitle.Trim();
        if (Project == null || string.IsNullOrWhiteSpace(trimmed))
            return;

        if (string.IsNullOrWhiteSpace(_currentPath))
        {
            PresentationTitle = trimmed;
            return;
        }

        if (string.Equals(Project.Manifest.Title, trimmed, StringComparison.Ordinal))
            return;

        await FlushPendingSaveAsync().ConfigureAwait(true);

        IPresentationItemActionService actions = App.Services.GetRequiredService<IPresentationItemActionService>();
        PresentationItemRenameResult renamed = await actions.RenamePresentationAsync(_currentPath, trimmed).ConfigureAwait(true);
        ApplyRenamedPath(renamed.NewPresentationPath, renamed.Title);
    }

    public void ApplyRenamedPath(string newPath, string title)
    {
        if (Project == null)
            return;

        Project.Manifest.Title = title;
        _currentPath = newPath;
        Project.SourcePath = newPath;
        _activePresentation.SetCurrentPresentation(Project, newPath);
        OnPropertyChanged(nameof(PresentationTitle));
        OnPropertyChanged(nameof(CurrentPath));
        StatusMessage = $"Renamed to {title}";
    }

    private void NotifySlideBackgroundProperties()
    {
        OnPropertyChanged(nameof(SelectedSlideInheritsBackground));
        OnPropertyChanged(nameof(HasSlideBackgroundOverride));
        OnPropertyChanged(nameof(CanAddSlideBackground));
        OnPropertyChanged(nameof(SelectedSlideBackgroundColor));
        OnPropertyChanged(nameof(SelectedSlideBackgroundOpacity));
        OnPropertyChanged(nameof(SelectedSlideBackgroundVisible));
        OnPropertyChanged(nameof(SelectedSlidePreview));
    }

    private string CurrentSlideBackgroundColor() =>
        SelectedSlide?.Background switch
        {
            SolidSlideBackground solid when !string.IsNullOrWhiteSpace(solid.Color) => solid.Color,
            TransparentSlideBackground transparent when !string.IsNullOrWhiteSpace(transparent.Color) => transparent.Color,
            GradientSlideBackground gradient when gradient.Stops.Count > 0 && !string.IsNullOrWhiteSpace(gradient.Stops[0].Color) => gradient.Stops[0].Color,
            _ => "#000000",
        };

    private void WriteSlideBackgroundColor(string? value, bool preserveOpacity, double opacity = 1)
    {
        if (SelectedSlide?.Background is not (SolidSlideBackground or TransparentSlideBackground))
            return;

        if (!TryReadBackgroundRgb(string.IsNullOrWhiteSpace(value) ? "#000000" : value, out byte r, out byte g, out byte b, out bool hadAlpha, out byte alpha))
            return;

        double nextOpacity = preserveOpacity
            ? hadAlpha ? alpha / 255d : SelectedSlideBackgroundOpacity
            : opacity;
        string color = FormatSlideBackgroundColor(r, g, b, nextOpacity);
        if (string.Equals(color, CurrentSlideBackgroundColor(), StringComparison.OrdinalIgnoreCase)
            && SelectedSlide.Background is SolidSlideBackground or TransparentSlideBackground)
            return;

        bool transparent = SelectedSlide.Background is TransparentSlideBackground;
        CommitSlideMutation(slide => slide.Background = transparent
            ? new TransparentSlideBackground { Color = color }
            : new SolidSlideBackground { Color = color });
        if (!_interactiveGeometryPreview)
            NotifySlideBackgroundProperties();
    }

    private static double ReadSlideBackgroundOpacity(string color)
    {
        if (!TryReadBackgroundRgb(color, out _, out _, out _, out bool hadAlpha, out byte alpha))
            return 1;

        return hadAlpha ? alpha / 255d : 1;
    }

    private static string FormatSlideBackgroundColor(byte r, byte g, byte b, double opacity)
    {
        byte alpha = (byte)Math.Round(Math.Clamp(opacity, 0d, 1d) * 255d);
        return alpha == 255
            ? $"#{r:X2}{g:X2}{b:X2}"
            : $"#{alpha:X2}{r:X2}{g:X2}{b:X2}";
    }

    private static bool TryReadBackgroundRgb(string text, out byte r, out byte g, out byte b, out bool hadAlpha, out byte alpha)
    {
        r = g = b = 0;
        alpha = 255;
        hadAlpha = false;
        string hex = text.Trim().TrimStart('#');
        if (hex.Length == 3)
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);

        if (hex.Length == 8)
        {
            hadAlpha = true;
            if (!byte.TryParse(hex[..2], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out alpha))
                return false;

            hex = hex[2..];
        }

        if (hex.Length != 6)
            return false;

        return byte.TryParse(hex[..2], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out r)
            && byte.TryParse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out g)
            && byte.TryParse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out b);
    }
}
