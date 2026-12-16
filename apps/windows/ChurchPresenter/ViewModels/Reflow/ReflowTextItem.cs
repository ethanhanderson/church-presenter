using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// One editable text block in the Reflow editor: the primary text of one slide plus its section.
/// Holds only the slide id, never the slide object, so a commit that replaces the project cannot leave it stale.
/// </summary>
public sealed partial class ReflowTextItem : ObservableObject
{
    private Action<ReflowTextItem>? _textChanged;
    private Action<ReflowTextItem>? _sectionChanged;

    public ReflowTextItem(
        string slideId,
        int ordinal,
        string text,
        string? section,
        IReadOnlyList<string> sectionOptions,
        double fontSize)
    {
        SlideId = slideId;
        Ordinal = ordinal;
        SectionOptions = sectionOptions;
        Text = text;
        Section = section ?? string.Empty;
        FontSize = fontSize;
    }

    public string SlideId { get; }

    public int Ordinal { get; }

    public bool IsFirst => Ordinal == 1;

    public IReadOnlyList<string> SectionOptions { get; }

    public string AutomationId => $"ReflowSlideText{Ordinal}";

    public string AutomationName => $"Slide {Ordinal} text";

    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Section { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double FontSize { get; set; }

    /// <summary>Connects the item to the view model after construction so the initial values raise no edit.</summary>
    public void Attach(Action<ReflowTextItem> textChanged, Action<ReflowTextItem> sectionChanged)
    {
        _textChanged = textChanged;
        _sectionChanged = sectionChanged;
    }

    partial void OnTextChanged(string value) => _textChanged?.Invoke(this);

    partial void OnSectionChanged(string value) => _sectionChanged?.Invoke(this);
}

/// <summary>A run of consecutive slides that share one section label. <see cref="Key"/> is the group header text.</summary>
public sealed class ReflowTextGroup : List<ReflowTextItem>
{
    public ReflowTextGroup(string key) => Key = key;

    public string Key { get; }
}

/// <summary>Asks the page to focus the text block of a slide and place the caret.</summary>
public sealed record ReflowFocusRequest(string SlideId, int CaretIndex);

/// <summary>Reads and writes the primary text of a slide with the same rules as <c>IReflowEditService</c>.</summary>
internal static class ReflowSlideText
{
    public static string Read(PresentationSlide slide)
    {
        TextLayer? layer = slide.Layers.OfType<TextLayer>().FirstOrDefault();
        SlideTextBlock? block = layer == null
            ? slide.TextBlocks.FirstOrDefault()
            : PresentationModelUtilities.ResolveTextBlock(slide, layer.TextBinding);
        return Normalize(block?.Text ?? layer?.Content ?? string.Empty);
    }

    public static void Write(PresentationSlide slide, string text)
    {
        TextLayer? layer = slide.Layers.OfType<TextLayer>().FirstOrDefault();
        if (layer != null)
        {
            PresentationModelUtilities.ApplyTextLayerContent(slide, layer, text);
            return;
        }

        SlideTextBlock? block = slide.TextBlocks.FirstOrDefault();
        if (block == null)
        {
            slide.TextBlocks.Add(PresentationModelUtilities.CreateTextBlock(text, "body", "Text"));
            return;
        }

        block.Text = text;
        block.UpdatedAt = DateTime.UtcNow.ToString("O");
    }

    /// <summary>A TextBox reports every line break as one character, so the stored text uses one too.</summary>
    public static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}
