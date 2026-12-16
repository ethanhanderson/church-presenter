using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros.Handlers;
using ChurchPresenter.Services.Show.Controls;
using ChurchPresenter.Services.Show.Take;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.Hosting;

/// <summary>
/// Registers the macro engine, its library, validator, condition evaluator, handlers, trigger service and its state source, the timer
/// override port, and the take ports that macros and the operator share (I161, I162, I163, I166, I168, I169; C800, C630, C802, C803, C805,
/// C806, C807, C812, C816). Requires: the host registers <see cref="IMidiPortService"/> and <see cref="IControlSettingsStore"/> (<c>ControlServiceRegistration</c>) for the midiOut handler.
/// </summary>
internal static class MacroServiceRegistration
{
    internal static IServiceCollection AddMacroServices(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IShowControlCommandBuilder, ShowControlCommandBuilder>();
        // One catalog instance serves both interfaces, so a media refresh fills the snapshot that the validator reads (C817).
        services.AddSingleton<MacroReferenceCatalog>();
        services.AddSingleton<IMacroReferenceCatalog>(provider => provider.GetRequiredService<MacroReferenceCatalog>());
        services.AddSingleton<IMacroReferenceRefresh>(provider => provider.GetRequiredService<MacroReferenceCatalog>());
        services.AddSingleton<IMacroMediaSource, MacroMediaSource>();

        // The timer handler has a constructor with this port; DI picks it, so a timer override runs (C807, I166).
        services.AddSingleton<ChurchPresenter.Services.Runtime.IShowTimerControl, ChurchPresenter.Services.Runtime.ShowTimerControl>();

        services.AddTakePorts();
        services.AddMacroHandlers();

        services.AddSingleton<IMacroValidator, MacroValidator>();
        services.AddSingleton<IMacroLibraryService, MacroLibraryService>();
        services.AddSingleton<IMacroDeferredEffects, MacroDeferredEffects>();
        services.AddSingleton<IMacroVariableStore, MacroVariableStore>();
        // The engine takes the evaluator as an optional constructor parameter; DI passes this registration to it (C805).
        services.AddSingleton<IMacroConditionEvaluator, MacroConditionEvaluator>();
        services.AddSingleton<IMacroAutomationService, MacroAutomationService>();
        // The trigger service takes the state source as an optional constructor parameter; DI passes this registration to it (C806).
        services.AddSingleton<IMacroTriggerStateSource, MacroTriggerStateSource>();
        services.AddSingleton<IMacroTriggerService, MacroTriggerService>();

        // The macro editor (C808): the palette reads the handler registry; each editor session saves only through the library (I172).
        services.AddSingleton<IActionPalette, ActionPalette>();
        services.AddSingleton<IMacroEditorService, MacroEditorService>();
        services.AddSingleton<IMacroReferenceOptions, MacroReferenceOptions>();

        // The Show page Macros panel (C825): every panel change goes through one editor session or the library (I173).
        services.AddSingleton<IMacroPanelService, MacroPanelService>();
        // The panel's shown collection, filter, and view mode: machine state, never Show.json (C825).
        services.AddSingleton<IMacroPanelStateStore, MacroPanelStateStore>();

        return services;
    }

    // The slide and playlist take ports. One instance each, so the go-to-next timer of each layer and the live-row cursor of each
    // playlist are shared by every caller (C803, C816). The override store is session-only (I169).
    private static void AddTakePorts(this IServiceCollection services)
    {
        services.AddSingleton<ISlideDestinationOverride, SlideDestinationOverride>();
        services.AddSingleton<IPresentationTakeService, PresentationTakeService>();
        services.AddSingleton<PlaylistItemTakeService>();
        services.AddSingleton<IPlaylistItemTakeService>(provider => provider.GetRequiredService<PlaylistItemTakeService>());
        services.AddSingleton<IPlaylistLiveRowCursor>(provider => provider.GetRequiredService<PlaylistItemTakeService>());
    }

    // Each handler is one IMacroActionHandler; the registry takes them all (C802). The Phase 3 kind capture has none yet (C823).
    private static void AddMacroHandlers(this IServiceCollection services)
    {
        // Phase 1.
        services.AddSingleton<IMacroActionHandler, ClearAllMacroHandler>();
        services.AddSingleton<IMacroActionHandler, ClearGroupMacroHandler>();
        services.AddSingleton<IMacroActionHandler, ClearLayersMacroHandler>();
        services.AddSingleton<IMacroActionHandler, MessageMacroHandler>();
        services.AddSingleton<IMacroActionHandler, PropMacroHandler>();
        services.AddSingleton<IMacroActionHandler, SetLookMacroHandler>();
        services.AddSingleton<IMacroActionHandler, SetStageLayoutMacroHandler>();
        services.AddSingleton<IMacroActionHandler, StageMessageMacroHandler>();
        services.AddSingleton<IMacroActionHandler, TimerMacroHandler>();

        // Phase 2.
        services.AddSingleton<IMacroActionHandler, NextBuildMacroHandler>();
        services.AddSingleton<IMacroActionHandler, ReleaseClearMacroHandler>();
        services.AddSingleton<IMacroActionHandler, SetVariableMacroHandler>();
        services.AddSingleton<IMacroActionHandler, SetSlideDestinationMacroHandler>();
        services.AddSingleton<IMacroActionHandler, VideoInputMacroHandler>();
        services.AddSingleton<IMacroActionHandler, TakeSlideMacroHandler>();
        services.AddSingleton<IMacroActionHandler, TakePlaylistItemMacroHandler>();
        services.AddSingleton<IMacroActionHandler, AudioCueMacroHandler>();
        services.AddSingleton<IMacroActionHandler, MediaItemMacroHandler>();

        // Phase 3. The MIDI port is a host adapter (C809).
        services.AddSingleton<IMacroActionHandler, MidiOutMacroHandler>();

        // The take handler reaches the engine (take port -> slide actions -> engine), and the engine takes the registry, so the
        // engine and the validator get a registry that builds the handlers on first use. That breaks the constructor cycle.
        services.AddSingleton<MacroActionHandlerRegistry>();
        services.AddSingleton<IMacroActionHandlerRegistry, DeferredMacroActionHandlerRegistry>();
    }
}
