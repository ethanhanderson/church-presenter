using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>Result and shape-check helpers shared by the Phase 1 handlers. Reads no configuration and dispatches nothing.</summary>
internal static class MacroHandlerSupport
{
    /// <summary>A Succeeded step for the action.</summary>
    public static MacroStepResult Succeeded(MacroAction action, MacroRunContext context, DispatchReceipt? receipt = null) =>
        new(action.Id, context.CurrentMacroId, MacroStepOutcome.Succeeded, Receipt: receipt);

    /// <summary>A Failed step for the action.</summary>
    public static MacroStepResult Failed(MacroAction action, MacroRunContext context, MacroStepError error, string detail) =>
        new(action.Id, context.CurrentMacroId, MacroStepOutcome.Failed, error, detail);

    /// <summary>A Cancelled step for the action.</summary>
    public static MacroStepResult Cancelled(MacroAction action, MacroRunContext context) =>
        new(action.Id, context.CurrentMacroId, MacroStepOutcome.Cancelled, MacroStepError.Cancelled);

    /// <summary>The step for a reference that did not resolve.</summary>
    public static MacroStepResult Unknown(MacroAction action, MacroRunContext context, string what, string id) =>
        Failed(action, context, MacroStepError.UnknownReference, $"{what} '{id}' does not exist");

    /// <summary>The step for a receipt that did not succeed. A null receipt counts as a failure. Gap: C104 (the receipt carries no LiveCommandErrorCode, so DispatchError stays None).</summary>
    public static MacroStepResult FromReceipt(MacroAction action, MacroRunContext context, DispatchReceipt? receipt) =>
        receipt is { Succeeded: true }
            ? Succeeded(action, context, receipt)
            : new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Failed, MacroStepError.DispatchFailed, receipt?.Error ?? "dispatch returned no receipt", Receipt: receipt);

    /// <summary>An InvalidParameter finding at <paramref name="path"/>.</summary>
    public static MacroValidationResult Invalid(string path, string message) =>
        new(MacroValidationError.InvalidParameter, path, message);

    // The operator reads these messages in the Macros panel, the macro editor, and the run log, so they name the thing in plain words, never the JSON key.
    private static readonly Dictionary<string, string> FieldNames = new(StringComparer.Ordinal)
    {
        ["audioCueId"] = "an audio cue",
        ["clearGroupId"] = "a clear group",
        ["mediaItemId"] = "a media item",
        ["layerId"] = "a layer",
        ["messageId"] = "a message",
        ["propId"] = "a prop",
        ["lookId"] = "a look",
        ["screenId"] = "a stage screen",
        ["layoutId"] = "a stage layout",
        ["name"] = "a variable name",
        ["playlistId"] = "a playlist",
        ["itemId"] = "a playlist item",
        ["presentation.path"] = "a presentation",
        ["presentation.layerId"] = "a layer",
        ["slide.slideId"] = "a slide",
        ["slide.groupLabel"] = "a slide group",
        ["timerId"] = "a timer",
        ["inputId"] = "a video input",
    };

    /// <summary>The plain name of the field at <paramref name="path"/>, for messages ("a timer"). Ensures: "a value" for an unknown path.</summary>
    public static string FieldName(string path) => FieldNames.TryGetValue(path, out string? name) ? name : "a value";

    /// <summary>Shape check of one reference id: not null, not empty, not white space.</summary>
    public static MacroValidationResult CheckId(string? id, string path) =>
        string.IsNullOrWhiteSpace(id) ? Invalid(path, $"Choose {FieldName(path)}.") : MacroValidationResult.Valid;

    /// <summary>
    /// Runs an effect step. Ensures: a token already cancelled gives Cancelled and runs nothing; a shape error gives InvalidParameter and runs nothing;
    /// an <see cref="OperationCanceledException"/> gives Cancelled only when the run token is cancelled, else DispatchFailed; any other exception gives DispatchFailed. Never throws.
    /// </summary>
    public static async Task<MacroStepResult> GuardAsync(IMacroActionHandler handler, MacroAction action, MacroRunContext context, Func<Task<MacroStepResult>> body)
    {
        if (context.CancellationToken.IsCancellationRequested)
            return Cancelled(action, context);

        MacroValidationResult shape = handler.ValidateShape(action);
        if (!shape.IsValid)
            return Failed(action, context, MacroStepError.InvalidParameter, shape.Message ?? "invalid parameter");

        try
        {
            return await body().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            return Cancelled(action, context);
        }
        catch (Exception exception)
        {
            return Failed(action, context, MacroStepError.DispatchFailed, exception.Message);
        }
    }

    /// <summary>
    /// Resolves a layer id through the catalog. Returns null when it resolves (<paramref name="layer"/> is set), else the Failed step
    /// (UnknownReference, or DisabledReference for a disabled layer).
    /// </summary>
    public static MacroStepResult? ResolveLayer(IMacroReferenceCatalog catalog, string id, MacroAction action, MacroRunContext context, out LayerId layer)
    {
        layer = default;
        if (!catalog.LayerExists(id) || !LayerId.TryNormalize(id, out layer))
            return Unknown(action, context, "layer", id);

        return catalog.LayerEnabled(id)
            ? null
            : Failed(action, context, MacroStepError.DisabledReference, $"layer '{id}' is disabled");
    }

    /// <summary>Shape check of an optional reference id: null is fine, a white-space id is not.</summary>
    public static MacroValidationResult CheckOptionalId(string? id, string path) =>
        id is not null && string.IsNullOrWhiteSpace(id) ? Invalid(path, $"Choose {FieldName(path)}, or leave it empty.") : MacroValidationResult.Valid;

    /// <summary>Shape check of a layer id list: at least one id, none empty.</summary>
    public static MacroValidationResult CheckIdList(IReadOnlyList<string>? ids, string path)
    {
        if (ids is null || ids.Count == 0)
            return Invalid(path, "Choose at least one layer.");

        for (int index = 0; index < ids.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(ids[index]))
                return Invalid($"{path}[{index}]", "One layer choice is empty. Choose a layer or remove it.");
        }

        return MacroValidationResult.Valid;
    }
}
