using System.Reflection;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Hosting;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Runtime;
using ChurchPresenter.Services.Show.Sidebar;
using ChurchPresenter.Services.Show.Take;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.App.Tests.Hosting;

/// <summary>Checks the macro graph resolves with the host registration (C800, C630, C802, C803, C805, C806, C807, C809, C812, C816, C817).</summary>
[TestClass]
public sealed class MacroServiceRegistrationTests
{
    [TestMethod]
    public void Macro_graph_resolves_with_validation_and_holds_one_handler_per_built_kind()
    {
        using ServiceProvider provider = BuildProvider();

        Assert.IsNotNull(provider.GetRequiredService<IMacroAutomationService>());
        Assert.IsNotNull(provider.GetRequiredService<IMacroTriggerService>());
        Assert.IsNotNull(provider.GetRequiredService<IMacroLibraryService>());
        Assert.IsNotNull(provider.GetRequiredService<ISlideActionExecutionService>());
        Assert.IsNotNull(provider.GetRequiredService<IMacroConditionEvaluator>());
        Assert.IsNotNull(provider.GetRequiredService<IMacroMediaSource>());
        Assert.IsNotNull(provider.GetRequiredService<ISlideDestinationOverride>());
        Assert.IsNotNull(provider.GetRequiredService<IPresentationTakeService>());
        Assert.IsNotNull(provider.GetRequiredService<IMacroPanelService>());
        Assert.IsInstanceOfType<MacroPanelStateStore>(provider.GetRequiredService<IMacroPanelStateStore>(), "the panel view state is machine state, never Show.json (C825)");
        // Nine Phase 1 handlers, nine Phase 2 handlers (C802), and the Phase 3 midiOut handler (C809); capture has none yet (C823).
        Assert.HasCount(19, provider.GetServices<IMacroActionHandler>());
        Assert.HasCount(19, provider.GetRequiredService<IMacroActionHandlerRegistry>().All);
        Assert.AreSame(provider.GetRequiredService<IMacroAutomationService>(), provider.GetRequiredService<IMacroAutomationService>());
    }

    [TestMethod]
    public void One_instance_serves_the_catalog_and_its_refresh_and_the_playlist_take_and_its_cursor()
    {
        using ServiceProvider provider = BuildProvider();

        Assert.AreSame<object>(provider.GetRequiredService<IMacroReferenceCatalog>(), provider.GetRequiredService<IMacroReferenceRefresh>());
        Assert.AreSame<object>(provider.GetRequiredService<IPlaylistItemTakeService>(), provider.GetRequiredService<IPlaylistLiveRowCursor>());
    }

    [TestMethod]
    public void C805_the_engine_gets_the_registered_condition_evaluator()
    {
        using ServiceProvider provider = BuildProvider();

        IMacroAutomationService engine = provider.GetRequiredService<IMacroAutomationService>();
        FieldInfo field = typeof(MacroAutomationService).GetField("_conditions", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException("MacroAutomationService has no _conditions field");

        Assert.AreSame<object>(provider.GetRequiredService<IMacroConditionEvaluator>(), field.GetValue(engine));
    }

    [TestMethod]
    public void C806_the_trigger_service_gets_the_registered_state_source()
    {
        using ServiceProvider provider = BuildProvider();

        IMacroTriggerService triggers = provider.GetRequiredService<IMacroTriggerService>();
        FieldInfo field = typeof(MacroTriggerService).GetField("<stateSource>P", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException("MacroTriggerService has no captured stateSource field");

        Assert.AreSame<object>(provider.GetRequiredService<IMacroTriggerStateSource>(), field.GetValue(triggers));
    }

    [TestMethod]
    public void C807_the_timer_handler_gets_the_registered_timer_control()
    {
        using ServiceProvider provider = BuildProvider();

        IMacroActionHandler timer = provider.GetServices<IMacroActionHandler>().Single(handler => handler is ChurchPresenter.Services.Automation.Macros.Handlers.TimerMacroHandler);
        FieldInfo field = timer.GetType().GetField("_control", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException("TimerMacroHandler has no _control field");

        Assert.AreSame<object>(provider.GetRequiredService<IShowTimerControl>(), field.GetValue(timer));
    }

    private static ServiceProvider BuildProvider()
    {
        ServiceCollection services = new();
        // The collaborators the macro graph reads from the rest of the app; none of their members run while the graph builds.
        services.AddSingleton(Stub<ICueDispatcher>());
        services.AddSingleton(Stub<ISharedConfigService>());
        services.AddSingleton(Stub<ISettingsService>());
        services.AddSingleton(Stub<ILayerStackService>());
        services.AddSingleton(Stub<IOutputTopologyService>());
        services.AddSingleton(Stub<ILiveInputCatalog>());
        services.AddSingleton(Stub<ChurchPresenter.Services.Content.ICatalogService>());
        services.AddSingleton(Stub<ChurchPresenter.Services.Media.IMediaLibraryService>());
        services.AddSingleton(Stub<ChurchPresenter.Services.Media.ICuePreparationService>());
        services.AddSingleton(Stub<ICuePreparationCoordinator>());
        services.AddSingleton(Stub<ChurchPresenter.Services.Show.Workspace.IShowSessionCache>());
        services.AddSingleton(Stub<IPlaylistItemActivationService>());
        services.AddSingleton(Stub<IShowTimerService>());
        services.AddSingleton(Stub<ILiveSessionQueryService>());
        services.AddSingleton(Stub<IMidiPortService>());
        services.AddSingleton(Stub<IControlSettingsStore>());
        services.AddSingleton(Stub<ChurchPresenter.Services.Documents.IPresentationDocumentService>());
        services.AddSingleton(Stub<ChurchPresenter.Services.Content.IContentDirectoryService>());
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddSingleton<ISlideActionExecutionService, SlideActionExecutionService>();
        services.AddMacroServices();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private static T Stub<T>() where T : class => DispatchProxy.Create<T, ThrowingProxy>();

    public class ThrowingProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException($"{targetMethod?.Name} is not part of this test.");
    }
}
