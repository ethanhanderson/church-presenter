using ChurchPresenter.Services.Automation.Macros;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.Hosting;

/// <summary>
/// The <see cref="IMacroActionHandlerRegistry"/> that the engine and the validator get. It resolves the real
/// <see cref="MacroActionHandlerRegistry"/> (and so every handler) on the first member call, not at construction.
/// The take-slide handler reaches the engine through the take port and the slide actions, so building the handlers with the
/// engine would be a constructor cycle.
/// Requires: no member is called while the engine itself is being constructed.
/// Ensures: every member forwards to the provider's one <see cref="MacroActionHandlerRegistry"/> singleton. A failed resolve is not cached
/// (<see cref="LazyThreadSafetyMode.PublicationOnly"/>): the next call tries again. <c>App</c> touches <see cref="All"/> once at launch.
/// </summary>
internal sealed class DeferredMacroActionHandlerRegistry(IServiceProvider provider) : IMacroActionHandlerRegistry
{
    private readonly Lazy<MacroActionHandlerRegistry> _registry = new(
        () => provider.GetRequiredService<MacroActionHandlerRegistry>(),
        LazyThreadSafetyMode.PublicationOnly);

    /// <inheritdoc />
    public IReadOnlyList<IMacroActionHandler> All => _registry.Value.All;

    /// <inheritdoc />
    public IMacroActionHandler? Find(MacroAction action) => _registry.Value.Find(action);

    /// <inheritdoc />
    public bool TryGet(Type actionType, out IMacroActionHandler handler) => _registry.Value.TryGet(actionType, out handler);
}
