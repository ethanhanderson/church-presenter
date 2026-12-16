using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="TakeSlideAction"/>: takes a slide live through <see cref="IPresentationTakeService.TakeReferenceAsync"/> with the run source and correlation id (I162).
/// The slide is resolved when the step runs. A not found presentation or slide, no live slide, or a slide outside the arrangement fails with UnknownReference; a disabled slide with DisabledReference;
/// a failed preparation or a rejected layer with DispatchFailed. A slide-action run that was Rejected with MacroCycle fails the step with CycleAtRuntime, any other Rejected run with DispatchFailed. Gap: C803 (b) (no playlist: the stored destination comes from the first library reference).
/// </summary>
public sealed class TakeSlideMacroHandler(IMacroReferenceCatalog catalog, IPresentationTakeService take) : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IPresentationTakeService _take = take ?? throw new ArgumentNullException(nameof(take));

    /// <inheritdoc />
    public Type ActionType => typeof(TakeSlideAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        if (action is not TakeSlideAction slide || slide.Presentation is null || slide.Slide is null)
            return MacroHandlerSupport.Invalid("presentation", "Choose a presentation and a slide.");

        MacroValidationResult presentation = CheckPresentation(slide.Presentation);
        if (!presentation.IsValid)
            return presentation;

        MacroValidationResult reference = CheckSlide(slide.Slide);
        return reference.IsValid ? MacroHandlerSupport.CheckOptionalId(slide.LayerId, "layerId") : reference;
    }

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => RunAsync((TakeSlideAction)action, context));

    private static MacroValidationResult CheckPresentation(PresentationRef presentation) => presentation switch
    {
        PresentationRef.ByPath byPath => MacroHandlerSupport.CheckId(byPath.ContentRelativePath, "presentation.path"),
        PresentationRef.Live live => MacroHandlerSupport.CheckOptionalId(live.LayerId, "presentation.layerId"),
        _ => MacroHandlerSupport.Invalid("presentation", "Unknown presentation reference."),
    };

    private static MacroValidationResult CheckSlide(SlideRef slide) => slide switch
    {
        SlideRef.ById byId => MacroHandlerSupport.CheckId(byId.SlideId, "slide.slideId"),
        SlideRef.ByPosition byPosition => CheckAtLeastOne(byPosition.Position, "slide.position", "The slide number"),
        SlideRef.ByGroup byGroup => CheckGroup(byGroup),
        SlideRef.Relative => MacroValidationResult.Valid,
        _ => MacroHandlerSupport.Invalid("slide", "Unknown slide reference."),
    };

    private static MacroValidationResult CheckGroup(SlideRef.ByGroup group)
    {
        MacroValidationResult label = MacroHandlerSupport.CheckId(group.GroupLabel, "slide.groupLabel");
        return label.IsValid ? CheckAtLeastOne(group.Occurrence, "slide.occurrence", "The group occurrence") : label;
    }

    private static MacroValidationResult CheckAtLeastOne(int value, string path, string label) =>
        value < 1 ? MacroHandlerSupport.Invalid(path, $"{label} must be 1 or more.") : MacroValidationResult.Valid;

    private async Task<MacroStepResult> RunAsync(TakeSlideAction slide, MacroRunContext context)
    {
        LayerId? target = null;
        if (slide.LayerId is not null)
        {
            MacroStepResult? failure = MacroHandlerSupport.ResolveLayer(_catalog, slide.LayerId, slide, context, out LayerId layer);
            if (failure is not null)
                return failure;

            target = layer;
        }

        SlideTakeResult result = await _take.TakeReferenceAsync(
            slide.Presentation, slide.Slide, target, context.Source, context.CorrelationId, slide.RunSlideActions, context.CancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
            return MacroHandlerSupport.Failed(slide, context, MapError(result.Error), result.Message ?? $"slide take failed: {result.Error}");

        MacroStepResult? runFailure = CheckSlideActionRuns(slide, context, result);
        return runFailure ?? MacroHandlerSupport.Succeeded(slide, context, result.Receipt);
    }

    private static MacroStepResult? CheckSlideActionRuns(TakeSlideAction slide, MacroRunContext context, SlideTakeResult result)
    {
        foreach (MacroRunResult run in result.SlideActionRuns ?? [])
        {
            if (run.Outcome != MacroRunOutcome.Rejected)
                continue;

            return run.Validation?.Error == MacroValidationError.MacroCycle
                ? MacroHandlerSupport.Failed(slide, context, MacroStepError.CycleAtRuntime, $"slide action macro '{run.MacroId}' would re-enter a running macro")
                : MacroHandlerSupport.Failed(slide, context, MacroStepError.DispatchFailed, $"slide action macro '{run.MacroId}' was rejected: {run.Validation?.Error}");
        }

        return null;
    }

    private static MacroStepError MapError(SlideTakeError error) => error switch
    {
        SlideTakeError.PresentationNotFound or SlideTakeError.SlideNotFound or SlideTakeError.NotLive or SlideTakeError.NotInArrangement => MacroStepError.UnknownReference,
        SlideTakeError.SlideDisabled => MacroStepError.DisabledReference,
        _ => MacroStepError.DispatchFailed,
    };
}
