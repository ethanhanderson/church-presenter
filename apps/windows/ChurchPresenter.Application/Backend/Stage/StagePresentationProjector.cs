using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Stage;

/// <summary>
/// One slide in the live occurrence's resolved arrangement order, as the stage projector sees it.
/// </summary>
/// <param name="SlideId">Stable slide id.</param>
/// <param name="Text">Plain slide text.</param>
/// <param name="Notes">Slide notes. Playlist operator notes never feed the stage.</param>
/// <param name="GroupName">Group name, if the slide is in a group.</param>
/// <param name="GroupColor">Group color, if the slide is in a group.</param>
/// <param name="IsEnabled">False when the slide is disabled; the projector skips it.</param>
/// <param name="ChordChart">Local or imported chord text for the slide, if any (REQ-STG-002, CON-STG-001).</param>
public sealed record StageSlideEntry(
    string SlideId,
    string? Text,
    string? Notes,
    string? GroupName,
    string? GroupColor,
    bool IsEnabled = true,
    string? ChordChart = null);

/// <summary>
/// Input for one stage projection: the live occurrence's arrangement and its cursors.
/// </summary>
/// <param name="OccurrenceId">Live playlist occurrence id, or null when nothing is live.</param>
/// <param name="Arrangement">Slides in arrangement order, repeats included.</param>
/// <param name="AudienceIndex">Index into <paramref name="Arrangement"/> of the audience-live slide, or -1.</param>
/// <param name="StageOnlyIndex">Stage-only cursor index; when set, it drives the providers (REQ-AUT-006).</param>
/// <param name="Loops">True when the presentation loops, so next after the last slide is the first enabled slide.</param>
public sealed record StageProjectionInput(
    string? OccurrenceId,
    IReadOnlyList<StageSlideEntry> Arrangement,
    int AudienceIndex,
    int? StageOnlyIndex = null,
    bool Loops = false);

/// <summary>
/// Builds <see cref="StagePresentationSnapshot"/> from the live occurrence and its arrangement (REQ-STG-003).
/// <c>CuePipelineRuntime</c> produces <see cref="LiveRenderSessionState.StagePresentation"/> with it: it projects the
/// <see cref="StageCursor"/> of a slide take under the gate (See I10, I17).
/// </summary>
public interface IStagePresentationProjector
{
    /// <summary>
    /// Projects current and next stage values.
    /// Requires: <paramref name="input"/> is not null.
    /// Ensures: current = the entry at <c>StageOnlyIndex ?? AudienceIndex</c>; next = the next enabled entry in arrangement order,
    /// skipping disabled entries and keeping repeats; next is empty on the last slide unless <c>Loops</c>.
    /// Ensures: when <c>OccurrenceId</c> is null or the index is out of range, returns an empty snapshot and never throws.
    /// Ensures: reads only <paramref name="input"/>; never reads rendered pixels (See I110).
    /// </summary>
    StagePresentationSnapshot Project(StageProjectionInput input);
}

/// <summary>
/// The stage cursor of a slide take, frozen at take time (See I10).
/// A slide take on a Slide-role layer sets it with <see cref="IsStageOnly"/> false. A Stage only take sets it with <see cref="IsStageOnly"/> true
/// and writes no audience layer slot (See I17). The next slide take replaces it; a document, theme, or media edit never does.
/// </summary>
/// <param name="PresentationPath">Canonical path of the presentation that holds the slide.</param>
/// <param name="SlideId">Id of the slide at the cursor.</param>
/// <param name="InstanceKey">Arrangement instance key of the slide, when known.</param>
/// <param name="SlideIndex">Index of the slide in <paramref name="Arrangement"/>.</param>
/// <param name="IsStageOnly">True when the take was Stage only, so no audience layer shows this slide.</param>
/// <param name="Arrangement">The arrangement of the presentation at take time, repeats included.</param>
/// <param name="Loops">True when next after the last slide is the first enabled slide.</param>
public sealed record StageCursor(
    string PresentationPath,
    string SlideId,
    string? InstanceKey,
    int SlideIndex,
    bool IsStageOnly,
    IReadOnlyList<StageSlideEntry> Arrangement,
    bool Loops = false)
{
    /// <summary>
    /// Builds the projector input of the cursor.
    /// Ensures: a Stage only cursor sets <c>StageOnlyIndex</c> and no audience index; an audience cursor sets <c>AudienceIndex</c>.
    /// </summary>
    public StageProjectionInput ToProjectionInput() =>
        new(PresentationPath, Arrangement, IsStageOnly ? -1 : SlideIndex, IsStageOnly ? SlideIndex : null, Loops);
}

/// <summary>Projects stage current and next values from an arrangement and its cursor. A pure function of its input.</summary>
public sealed class StagePresentationProjector : IStagePresentationProjector
{
    /// <inheritdoc />
    public StagePresentationSnapshot Project(StageProjectionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        int index = input.StageOnlyIndex ?? input.AudienceIndex;
        if (input.OccurrenceId is null || index < 0 || index >= input.Arrangement.Count)
            return new StagePresentationSnapshot();

        StageSlideEntry current = input.Arrangement[index];
        StageSlideEntry? next = FindNext(input, index);
        return new StagePresentationSnapshot
        {
            CurrentSlideText = current.Text,
            NextSlideText = next?.Text,
            Notes = current.Notes,
            CurrentGroupName = current.GroupName,
            CurrentGroupColor = current.GroupColor,
        };
    }

    private static StageSlideEntry? FindNext(StageProjectionInput input, int index)
    {
        IReadOnlyList<StageSlideEntry> arrangement = input.Arrangement;
        for (int i = index + 1; i < arrangement.Count; i++)
        {
            if (arrangement[i].IsEnabled)
                return arrangement[i];
        }

        if (!input.Loops)
            return null;

        for (int i = 0; i <= index; i++)
        {
            if (arrangement[i].IsEnabled)
                return arrangement[i];
        }

        return null;
    }
}
