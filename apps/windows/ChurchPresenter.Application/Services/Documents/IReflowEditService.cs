namespace ChurchPresenter.Services.Documents;

/// <summary>Result of one Reflow edit. Warnings are non-blocking and never mean silent data loss.</summary>
public sealed record ReflowEditResult(PresentationProject Project, IReadOnlyList<string> Warnings);

/// <summary>
/// Reflow text edits as a projection over the same presentation document (REQ-EDT-016, AUTH-036, AUTH-037, AC-EDT-010, AC-010).
/// Return = line break (plain text edit); Ctrl+Enter = <see cref="InsertSlideBreak"/>; Delete/Backspace at the start of the
/// following slide = <see cref="CombineWithPrevious"/>. Both are structural and persist immediately (I71).
/// </summary>
public interface IReflowEditService
{
    /// <summary>
    /// Splits one slide's primary text at <paramref name="caretIndex"/>.
    /// Requires: <paramref name="slideId"/> exists; 0 &lt;= caretIndex &lt;= text length.
    /// Primary text is the first text layer's bound text block, or the first text block when the slide has no text layer.
    /// A line break at the split point is consumed, so neither part gains an empty line.
    /// Ensures: the left part keeps the slide id, notes, actions, media cues, transition, and builds.
    /// Ensures: the right part is a new slide id directly after it, in the same section group and in every arrangement
    /// occurrence of that group; no other slide id changes. Plain-text writes clear <c>notesRtf</c> (I78).
    /// </summary>
    ReflowEditResult InsertSlideBreak(PresentationProject project, string slideId, int caretIndex);

    /// <summary>
    /// Merges a slide into the slide before it in document order.
    /// Requires: <paramref name="slideId"/> exists and is not the first slide.
    /// Ensures: the previous slide id and its metadata survive; text is joined with a line break.
    /// Ensures: when the removed slide has notes, actions, media cues, a transition, or builds that would collide,
    /// the first slide's values win and one warning per dropped kind is returned (never a silent drop).
    /// Ensures: arrangements drop the removed id; no other slide id changes.
    /// </summary>
    ReflowEditResult CombineWithPrevious(PresentationProject project, string slideId);
}

/// <summary>
/// Pure document edits for Reflow: each call works on a deep clone of the input project and never mutates it.
/// The caller persists the returned project (I71). A missing slide or a first-slide combine throws
/// <see cref="InvalidOperationException"/>; an out-of-range caret throws <see cref="ArgumentOutOfRangeException"/>.
/// </summary>
public sealed class ReflowEditService : IReflowEditService
{
    private const string LineBreak = "\n";

    /// <inheritdoc />
    public ReflowEditResult InsertSlideBreak(PresentationProject project, string slideId, int caretIndex)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(slideId);

        PresentationProject clone = CloneKeepingSourcePath(project);
        int index = FindSlideIndex(clone, slideId);
        PresentationSlide left = clone.Slides[index];
        string text = ReadPrimaryText(left);
        if (caretIndex < 0 || caretIndex > text.Length)
            throw new ArgumentOutOfRangeException(nameof(caretIndex), caretIndex, "The caret must be inside the slide text.");

        string leftText = TrimOneTrailingBreak(text[..caretIndex]);
        string rightText = TrimOneLeadingBreak(text[caretIndex..]);
        PresentationSlide right = CreateRightSlide(left, rightText);
        WritePrimaryText(left, leftText);
        left.UpdatedAt = right.CreatedAt;

        clone.Slides.Insert(index + 1, right);
        InsertIntoArrangement(clone.Arrangement, left.Id, right.Id);
        return new ReflowEditResult(clone, []);
    }

    /// <inheritdoc />
    public ReflowEditResult CombineWithPrevious(PresentationProject project, string slideId)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(slideId);

        PresentationProject clone = CloneKeepingSourcePath(project);
        int index = FindSlideIndex(clone, slideId);
        if (index == 0)
            throw new InvalidOperationException($"Slide '{slideId}' is the first slide and has no previous slide.");

        PresentationSlide previous = clone.Slides[index - 1];
        PresentationSlide removed = clone.Slides[index];
        var warnings = new List<string>();

        JoinPrimaryText(previous, removed);
        MergeMetadata(previous, removed, warnings);
        previous.UpdatedAt = DateTime.UtcNow.ToString("O");

        clone.Slides.RemoveAt(index);
        RemoveFromArrangement(clone.Arrangement, removed.Id);
        return new ReflowEditResult(clone, warnings);
    }

    private static PresentationProject CloneKeepingSourcePath(PresentationProject project)
    {
        PresentationProject clone = PresentationModelUtilities.CloneProject(project);
        clone.SourcePath = project.SourcePath;
        return clone;
    }

    private static int FindSlideIndex(PresentationProject project, string slideId)
    {
        int index = project.Slides.FindIndex(slide => string.Equals(slide.Id, slideId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            throw new InvalidOperationException($"Could not find slide '{slideId}'.");

        return index;
    }

    private static string ReadPrimaryText(PresentationSlide slide)
    {
        TextLayer? layer = slide.Layers.OfType<TextLayer>().FirstOrDefault();
        SlideTextBlock? block = layer == null
            ? slide.TextBlocks.FirstOrDefault()
            : PresentationModelUtilities.ResolveTextBlock(slide, layer.TextBinding);
        return block?.Text ?? layer?.Content ?? string.Empty;
    }

    private static void WritePrimaryText(PresentationSlide slide, string text)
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

    private static string TrimOneLeadingBreak(string text)
    {
        if (text.StartsWith("\r\n", StringComparison.Ordinal))
            return text[2..];

        return text.StartsWith('\n') || text.StartsWith('\r') ? text[1..] : text;
    }

    private static string TrimOneTrailingBreak(string text)
    {
        if (text.EndsWith("\r\n", StringComparison.Ordinal))
            return text[..^2];

        return text.EndsWith('\n') || text.EndsWith('\r') ? text[..^1] : text;
    }

    /// <summary>Clones the left slide for its layout, then clears every per-slide cue so only the left slide keeps them.</summary>
    private static PresentationSlide CreateRightSlide(PresentationSlide left, string text)
    {
        PresentationSlide right = PresentationModelUtilities.CloneSlide(left);
        string now = DateTime.UtcNow.ToString("O");
        right.Id = Guid.NewGuid().ToString("N");
        right.CreatedAt = now;
        right.UpdatedAt = now;
        right.Notes = null;
        right.NotesRtf = null;
        right.HotKey = null;
        right.GoToNextTimerId = null;
        right.Actions = [];
        right.MediaCues = [];
        right.BuildSteps = [];
        right.Animations = new SlideAnimations();
        WritePrimaryText(right, text);
        return right;
    }

    private static void InsertIntoArrangement(PresentationArrangement arrangement, string leftId, string rightId)
    {
        if (!InsertAfter(arrangement.Order, leftId, rightId))
            arrangement.Order.Add(rightId);

        // Arrangements reference section groups, so one insert here reaches every occurrence of the group.
        foreach (SectionGroup group in arrangement.Sections)
            InsertAfter(group.SlideIds, leftId, rightId);
    }

    private static bool InsertAfter(List<string> ids, string afterId, string newId)
    {
        int index = ids.FindIndex(id => string.Equals(id, afterId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return false;

        ids.Insert(index + 1, newId);
        return true;
    }

    private static void RemoveFromArrangement(PresentationArrangement arrangement, string slideId)
    {
        bool IsRemoved(string id) => string.Equals(id, slideId, StringComparison.OrdinalIgnoreCase);

        arrangement.Order.RemoveAll(IsRemoved);
        foreach (SectionGroup group in arrangement.Sections)
            group.SlideIds.RemoveAll(IsRemoved);

        HashSet<string> emptyGroupIds = arrangement.Sections
            .Where(group => group.SlideIds.Count == 0)
            .Select(group => group.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (emptyGroupIds.Count == 0)
            return;

        arrangement.Sections.RemoveAll(group => emptyGroupIds.Contains(group.Id));
        foreach (NamedArrangement named in arrangement.Arrangements)
            named.Groups.RemoveAll(reference => emptyGroupIds.Contains(reference.SectionGroupId));
    }

    private static void JoinPrimaryText(PresentationSlide previous, PresentationSlide removed)
    {
        string first = ReadPrimaryText(previous);
        string second = ReadPrimaryText(removed);
        string joined = first.Length > 0 && second.Length > 0 ? first + LineBreak + second : first + second;
        WritePrimaryText(previous, joined);
    }

    private static void MergeMetadata(PresentationSlide first, PresentationSlide second, List<string> warnings)
    {
        string id = second.Id;
        MergeKind("notes", HasNotes(first), HasNotes(second), id, warnings, () =>
        {
            first.Notes = second.Notes;
            first.NotesRtf = second.NotesRtf;
        });
        MergeKind("actions", first.Actions.Count > 0, second.Actions.Count > 0, id, warnings, () => first.Actions.AddRange(second.Actions));
        MergeKind("media cues", first.MediaCues.Count > 0, second.MediaCues.Count > 0, id, warnings, () => first.MediaCues.AddRange(second.MediaCues));
        MergeKind("transition", first.Animations?.Transition != null, second.Animations?.Transition != null, id, warnings, () =>
        {
            first.Animations ??= new SlideAnimations();
            first.Animations.Transition = second.Animations!.Transition;
        });

        // Builds point at layer ids of the removed slide, so they can never move to the first slide.
        MergeKind("builds", HasBuilds(first), HasBuilds(second), id, warnings, adopt: null);
        // The join carries text only; any other layer or text block of the removed slide is dropped, so say so.
        MergeKind("layers", firstHas: true, HasExtraContent(second), id, warnings, adopt: null);
    }

    private static void MergeKind(string kind, bool firstHas, bool secondHas, string removedId, List<string> warnings, Action? adopt)
    {
        if (!secondHas)
            return;

        if (!firstHas && adopt != null)
        {
            adopt();
            return;
        }

        warnings.Add($"Combine dropped the {kind} of slide '{removedId}'. The previous slide keeps its own {kind}.");
    }

    private static bool HasNotes(PresentationSlide slide) =>
        !string.IsNullOrWhiteSpace(slide.Notes) || !string.IsNullOrWhiteSpace(slide.NotesRtf);

    private static bool HasBuilds(PresentationSlide slide) =>
        slide.BuildSteps.Count > 0 || slide.Animations is { BuildIn.Count: > 0 } or { BuildOut.Count: > 0 };

    private static bool HasExtraContent(PresentationSlide slide)
    {
        int primaryLayers = slide.Layers.OfType<TextLayer>().Any() ? 1 : 0;
        return slide.Layers.Count > primaryLayers || slide.TextBlocks.Count > 1;
    }
}
