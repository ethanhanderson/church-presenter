namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>Handles <see cref="SetVariableAction"/>: changes a session variable in <see cref="IMacroVariableStore"/>. Dispatches nothing.</summary>
public sealed class SetVariableMacroHandler(IMacroVariableStore variables) : IMacroEffectHandler
{
    private readonly IMacroVariableStore _variables = variables ?? throw new ArgumentNullException(nameof(variables));

    /// <inheritdoc />
    public Type ActionType => typeof(SetVariableAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckId((action as SetVariableAction)?.Name, "name");

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => Task.FromResult(Apply((SetVariableAction)action, context)));

    private MacroStepResult Apply(SetVariableAction set, MacroRunContext context)
    {
        _variables.Apply(set.Name, set.Operation, set.Value ?? MacroValue.None);
        return MacroHandlerSupport.Succeeded(set, context);
    }
}
