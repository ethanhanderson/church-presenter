using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Controls;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros.Handlers;

/// <summary>Reference catalog double: every id exists unless it is listed in <see cref="Missing"/>; layers in <see cref="DisabledLayers"/> exist but are disabled.</summary>
internal sealed class ConfigurableReferenceCatalog : IMacroReferenceCatalog
{
    public HashSet<string> Missing { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> DisabledLayers { get; } = new(StringComparer.OrdinalIgnoreCase);

    private bool Has(string id) => !Missing.Contains(id);

    public bool LayerExists(string layerId) => Has(layerId);

    public bool LayerEnabled(string layerId) => Has(layerId) && !DisabledLayers.Contains(layerId);

    public OutputLayerKind? LayerRole(string layerId) => Has(layerId) ? OutputLayerKind.Slide : null;

    public bool ClearGroupExists(string clearGroupId) => Has(clearGroupId);

    public bool LookExists(string lookId) => Has(lookId);

    public bool StageScreenExists(string screenId) => Has(screenId);

    public bool StageLayoutExists(string screenId, string layoutId) => Has(layoutId);

    public bool TimerExists(string timerId) => Has(timerId);

    public bool MessageExists(string messageId) => Has(messageId);

    public bool PropExists(string propId) => Has(propId);

    public bool AudioCueExists(string audioCueId) => Has(audioCueId);

    public bool MediaItemExists(string mediaItemId) => Has(mediaItemId);

    public bool LiveInputExists(string inputId) => Has(inputId);

    public bool PlaylistExists(string playlistId) => Has(playlistId);

    public bool PlaylistItemExists(string playlistId, string itemId) => Has(itemId);
}

/// <summary>Builder double that makes real commands through <see cref="LiveCommandExecutor"/> and records the sources it was given.</summary>
internal sealed class FakeCommandBuilder : IShowControlCommandBuilder
{
    public List<LiveCommandSource> Sources { get; } = [];

    /// <summary>Ids the builder reports as not stored (null), though the catalog accepts them.</summary>
    public HashSet<string> NullIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string>? LastTokens { get; private set; }

    public string? LastStageText { get; private set; }

    public LiveCommand? BuildMessage(string messageId, IReadOnlyDictionary<string, string>? tokenValues, LiveCommandSource source)
    {
        LastTokens = tokenValues;
        if (NullIds.Contains(messageId))
            return null;

        return Overlay(messageId, OverlayContentKind.Message, true, source);
    }

    public LiveCommand? BuildHideMessage(string messageId, LiveCommandSource source) => NullIds.Contains(messageId) ? null : Overlay(messageId, OverlayContentKind.Message, false, source);

    public LiveCommand? BuildProp(string propId, bool show, LiveCommandSource source) => NullIds.Contains(propId) ? null : Overlay(propId, OverlayContentKind.Prop, show, source);

    public LiveCommand? BuildLook(string lookId, LiveCommandSource source)
    {
        Sources.Add(source);
        return NullIds.Contains(lookId) ? null : LiveCommandExecutor.SetLook(new LookPreset { Id = lookId }, source);
    }

    public LiveCommand BuildStageMessage(string? text, bool show, LiveCommandSource source)
    {
        LastStageText = text;
        return Overlay("stage-message", OverlayContentKind.StageMessage, show, source)!;
    }

    private LiveCommand Overlay(string id, OverlayContentKind kind, bool visible, LiveCommandSource source)
    {
        Sources.Add(source);
        return LiveCommandExecutor.SetOverlay(new OverlayContentState { Id = id, Kind = kind, IsVisible = visible }, source);
    }
}

/// <summary>Deferred effects double that keeps scheduled effects so a test can run them.</summary>
internal sealed class RecordingDeferredEffects : IMacroDeferredEffects
{
    public Dictionary<string, (TimeSpan Delay, Func<CancellationToken, Task> Effect)> Scheduled { get; } = [];

    public List<string> Cancelled { get; } = [];

    public void Schedule(string key, TimeSpan delay, Func<CancellationToken, Task> effect) => Scheduled[key] = (delay, effect);

    public bool Cancel(string key)
    {
        Cancelled.Add(key);
        return Scheduled.Remove(key);
    }

    public int CancelAll() => 0;
}

/// <summary>Run scope double for effect handlers that never use it.</summary>
internal sealed class NullRunScope : IMacroRunScope
{
    public Task<IReadOnlyList<MacroStepResult>> RunNestedAsync(IReadOnlyList<MacroAction> actions, string holderMacroId, MacroRunContext context) =>
        throw new NotSupportedException();

    public void EndRun(MacroRunOutcome outcome) => throw new NotSupportedException();
}

internal static class HandlerRun
{
    public static MacroRunContext Context(CancellationToken token = default) =>
        new(Guid.NewGuid(), "corr-1", new MacroRunRequest("m1", MacroTriggerKind.ShowControls, "detail"), ["m1"], token);
}
