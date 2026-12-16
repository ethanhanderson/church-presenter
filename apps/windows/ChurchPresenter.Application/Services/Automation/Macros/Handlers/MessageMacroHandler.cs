using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Services.Show.Controls;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="MessageAction"/>: shows or hides a configured message through <see cref="IShowControlCommandBuilder"/> (I161).
/// Ensures (Phase 2): each token value is expanded with <see cref="IMacroVariableStore.Expand"/> when the step runs, before the build.
/// Built (C805): unknown names stay as the literal <c>{name}</c>.
/// </summary>
public sealed class MessageMacroHandler(IMacroReferenceCatalog catalog, IShowControlCommandBuilder builder, IMacroVariableStore variables) : IMacroCommandHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IShowControlCommandBuilder _builder = builder ?? throw new ArgumentNullException(nameof(builder));
    private readonly IMacroVariableStore _variables = variables ?? throw new ArgumentNullException(nameof(variables));

    /// <inheritdoc />
    public Type ActionType => typeof(MessageAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckId((action as MessageAction)?.MessageId, "messageId");

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        var message = (MessageAction)action;
        command = !_catalog.MessageExists(message.MessageId)
            ? null
            : message.Show
                ? _builder.BuildMessage(message.MessageId, ExpandTokens(message.Tokens), context.Source)
                : _builder.BuildHideMessage(message.MessageId, context.Source);
        if (command is null)
            return MacroHandlerSupport.Unknown(action, context, "message", message.MessageId);

        command = command with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }

    private IReadOnlyDictionary<string, string>? ExpandTokens(IReadOnlyDictionary<string, string>? tokens)
    {
        if (tokens is null)
            return null;

        var expanded = new Dictionary<string, string>(tokens.Count, StringComparer.Ordinal);
        foreach ((string name, string value) in tokens)
            expanded[name] = _variables.Expand(value);

        return expanded;
    }
}
