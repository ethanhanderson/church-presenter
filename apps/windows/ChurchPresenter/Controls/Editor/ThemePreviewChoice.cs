using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

/// <summary>Theme or theme-slide picker row: library item plus an offscreen thumbnail preview.</summary>
public sealed class ThemePreviewChoice : INotifyPropertyChanged
{
    private ImageSource? _thumbnail;
    private bool _isSelected;

    public ThemePreviewChoice(ThemeTemplate? theme, string name)
        : this(theme, theme?.Slides.FirstOrDefault(), name)
    {
    }

    public ThemePreviewChoice(ThemeTemplate? theme, ThemeTemplateSlide? slide, string name)
    {
        Theme = theme;
        ThemeSlide = slide;
        Name = name;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeTemplate? Theme { get; }

    public ThemeTemplateSlide? ThemeSlide { get; }

    public string Name { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
                return;

            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedCheckVisibility)));
        }
    }

    public Visibility SelectedCheckVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Offscreen-rendered theme preview produced by <c>ThumbnailEngine</c>.</summary>
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
        }
    }

    public Visibility ThemePreviewVisibility => ResolveSlide() == null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility NoThemePreviewVisibility => ResolveSlide() == null ? Visibility.Visible : Visibility.Collapsed;

    public PresentationProject? PreviewProject =>
        Theme == null
            ? null
            : new PresentationProject
            {
                Manifest = new PresentationManifest
                {
                    Title = Theme.Name,
                    AspectRatio = Theme.AspectRatio,
                    OutputScaleMode = PresentationModelUtilities.DefaultOutputScaleMode,
                    SlideSize = PresentationModelUtilities.GetBaseSlideSize(Theme.AspectRatio, Theme.BaseSize),
                },
                Slides = new List<PresentationSlide>(),
                Arrangement = new PresentationArrangement(),
            };

    public PresentationSlide? PreviewSlide =>
        ResolveSlide() is not { } slide
            ? null
            : new PresentationSlide
            {
                Id = slide.Id,
                Type = "theme",
                LayoutType = slide.LayoutType,
                SectionLabel = slide.Name,
                Background = PresentationModelUtilities.DeepClone(slide.Background),
                Layers = slide.Layers.Select(layer => PresentationModelUtilities.DeepClone(layer) ?? layer).ToList(),
                MediaCues = slide.MediaCues?.Select(cue => PresentationModelUtilities.DeepClone(cue) ?? cue).ToList() ?? new List<SlideMediaCue>(),
            };

    private ThemeTemplateSlide? ResolveSlide() => ThemeSlide ?? Theme?.Slides.FirstOrDefault();
}
