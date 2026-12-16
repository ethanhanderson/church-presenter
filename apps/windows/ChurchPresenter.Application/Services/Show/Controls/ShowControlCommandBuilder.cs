using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Show.Controls;

/// <summary>
/// Read-only port that turns a stored message, prop, Look, or stage message into the <see cref="LiveCommand"/> that shows or changes it.
/// Show Controls and the macro handlers both use it, so a panel click and a macro step build the same command from the same
/// stored data. It lives outside <c>Services/Automation/Macros/</c> because it reads Show configuration (I167).
/// </summary>
/// <remarks>
/// Ensures for every member: reads configuration only and never writes it; never dispatches; an id that is not stored
/// (compared case-insensitively) returns null; the caller, not the builder, stamps <c>CorrelationId</c> with <c>with</c>; the command's <c>Source</c> is the <c>source</c> argument; never throws for a blank id.
/// </remarks>
public interface IShowControlCommandBuilder
{
    /// <summary>
    /// Builds the command that shows a message on the Messages layer.
    /// Ensures: the text is the message template with each token replaced; a token value in <paramref name="tokenValues"/> (keyed by
    /// token id) overrides the stored default; a token with no value renders as its default or empty; a system clock token reads the clock now.
    /// </summary>
    LiveCommand? BuildMessage(string messageId, IReadOnlyDictionary<string, string>? tokenValues, LiveCommandSource source);

    /// <summary>Builds the command that hides a message. Ensures: the overlay state is not visible and keeps the message id.</summary>
    LiveCommand? BuildHideMessage(string messageId, LiveCommandSource source);

    /// <summary>
    /// Builds the command that shows or hides a prop on the Props layer.
    /// Ensures: the overlay carries the prop text and, when the prop names an asset, the render payload; the layer transition is the prop's stored transition.
    /// </summary>
    LiveCommand? BuildProp(string propId, bool show, LiveCommandSource source);

    /// <summary>
    /// Builds the command that makes a Look active: reads the stored <c>LookPreset</c> and returns <c>LiveCommandExecutor.SetLook(preset, source)</c>.
    /// Ensures: live-only; never writes settings or the saved active Look. An unknown Look id returns null.
    /// </summary>
    LiveCommand? BuildLook(string lookId, LiveCommandSource source);

    /// <summary>
    /// Builds the stage message command: an overlay of kind <c>StageMessage</c> with id <c>stage-message</c> (the command <c>ShowControlsService.SetStageMessageAsync</c> dispatches).
    /// Ensures: <paramref name="show"/> with non-empty <paramref name="text"/> is visible with that text; a hide, or a show with null or empty text, is not visible with <c>Text = ""</c>.
    /// Never null and never reads configuration.
    /// </summary>
    LiveCommand BuildStageMessage(string? text, bool show, LiveCommandSource source);
}


/// <summary>
/// Reads stored Show and output configuration and builds the <see cref="LiveCommand"/> for a message, prop, Look, or stage message. It builds no timer snapshot: timers go through IShowTimerService and IShowTimerControl (I166).
/// One copy of this logic serves <see cref="ShowControlsService"/> and the macro handlers. Reads on every call; never writes.
/// Ids compare case-insensitively, as in <see cref="ShowControlsService"/>. Not in DI until the host registers it.
/// </summary>
public sealed class ShowControlCommandBuilder(
    ISharedConfigService sharedConfig,
    ISettingsService settings,
    ILayerStackService layerStack,
    IOutputTopologyService topology) : IShowControlCommandBuilder
{
    private readonly ISharedConfigService _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly ISettingsService _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly ILayerStackService _layerStack = layerStack ?? throw new ArgumentNullException(nameof(layerStack));
    private readonly IOutputTopologyService _topology = topology ?? throw new ArgumentNullException(nameof(topology));

    /// <inheritdoc />
    public LiveCommand? BuildMessage(string messageId, IReadOnlyDictionary<string, string>? tokenValues, LiveCommandSource source)
    {
        ShowMessageDefinition? message = FindMessage(messageId);
        if (message == null)
            return null;

        Dictionary<string, string> values = ResolveTokenValues(message, tokenValues);
        return LiveCommandExecutor.SetOverlay(new OverlayContentState
        {
            Id = message.Id,
            Name = message.Name,
            Kind = OverlayContentKind.Message,
            IsVisible = true,
            Text = ResolveTemplateText(message.Template, message.Tokens, values),
            Tokens = values,
        }, source);
    }

    /// <inheritdoc />
    public LiveCommand? BuildHideMessage(string messageId, LiveCommandSource source)
    {
        ShowMessageDefinition? message = FindMessage(messageId);
        if (message == null)
            return null;

        return LiveCommandExecutor.SetOverlay(new OverlayContentState
        {
            Id = message.Id,
            Name = message.Name,
            Kind = OverlayContentKind.Message,
            IsVisible = false,
            Text = message.Template,
        }, source);
    }

    /// <inheritdoc />
    public LiveCommand? BuildProp(string propId, bool show, LiveCommandSource source)
    {
        ShowPropDefinition? prop = string.IsNullOrWhiteSpace(propId)
            ? null
            : _sharedConfig.Show.Props.FirstOrDefault(item => IdEquals(item.Id, propId));
        if (prop == null)
            return null;

        return LiveCommandExecutor.SetOverlay(
            new OverlayContentState
            {
                Id = prop.Id,
                Name = prop.Name,
                Kind = OverlayContentKind.Prop,
                IsVisible = show,
                Text = prop.Text,
                Payload = BuildPropPayload(prop),
            },
            source,
            TransitionResolver.ToLayerTransition(prop.Transition));
    }

    /// <inheritdoc />
    public LiveCommand? BuildLook(string lookId, LiveCommandSource source)
    {
        OutputLookDefinition? look = string.IsNullOrWhiteSpace(lookId)
            ? null
            : _sharedConfig.Output.Looks.FirstOrDefault(item => IdEquals(item.Id, lookId));
        return look == null
            ? null
            : LiveCommandExecutor.SetLook(ConvertLook(look, _topology.AudienceScreens, _layerStack.Current), source);
    }

    /// <inheritdoc />
    public LiveCommand BuildStageMessage(string? text, bool show, LiveCommandSource source)
    {
        bool visible = show && !string.IsNullOrEmpty(text);
        return LiveCommandExecutor.SetOverlay(new OverlayContentState
        {
            Id = "stage-message",
            Name = "Stage Message",
            Kind = OverlayContentKind.StageMessage,
            IsVisible = visible,
            Text = visible ? text! : string.Empty,
        }, source);
    }

    private ShowMessageDefinition? FindMessage(string messageId) =>
        string.IsNullOrWhiteSpace(messageId)
            ? null
            : _sharedConfig.Show.Messages.FirstOrDefault(item => IdEquals(item.Id, messageId));

    private static Dictionary<string, string> ResolveTokenValues(
        ShowMessageDefinition message,
        IReadOnlyDictionary<string, string>? runtimeTokens)
    {
        Dictionary<string, string> values = message.Tokens.ToDictionary(
            static token => token.Id,
            static token => token.DefaultValue ?? string.Empty,
            StringComparer.OrdinalIgnoreCase);
        if (runtimeTokens != null)
        {
            foreach (KeyValuePair<string, string> token in runtimeTokens)
                values[token.Key] = token.Value;
        }

        foreach (ShowMessageTokenDefinition token in message.Tokens.Where(static token => string.Equals(token.Kind, "systemClock", StringComparison.OrdinalIgnoreCase)))
            values[token.Id] = DateTime.Now.ToShortTimeString();

        return values;
    }

    private static string ResolveTemplateText(
        string template,
        IReadOnlyList<ShowMessageTokenDefinition> tokenDefinitions,
        IReadOnlyDictionary<string, string> values)
    {
        string result = template ?? string.Empty;
        foreach (ShowMessageTokenDefinition token in tokenDefinitions)
        {
            string value = values.TryGetValue(token.Id, out string? resolved) ? resolved : token.DefaultValue ?? string.Empty;
            result = result.Replace($"[{token.Name}]", value, StringComparison.OrdinalIgnoreCase)
                .Replace($"[{token.Id}]", value, StringComparison.OrdinalIgnoreCase)
                .Replace($"{{{token.Id}}}", value, StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    private static RenderPayloadDescriptor? BuildPropPayload(ShowPropDefinition prop)
    {
        if (string.IsNullOrWhiteSpace(prop.AssetReference))
            return null;

        return new RenderPayloadDescriptor
        {
            Id = $"prop:{prop.Id}",
            Kind = RenderPayloadKind.Overlay,
            DisplayName = string.IsNullOrWhiteSpace(prop.Name) ? "Prop" : prop.Name,
            SourceReference = prop.AssetReference,
            Detail = new OverlayRenderPayload
            {
                OverlayId = prop.Id,
                OverlayKind = OverlayContentKind.Prop.ToString(),
            },
        };
    }

    // Same conversion as LayerRouter.ConvertLook (the live path). Keep the two in step until LayerRouter calls this one. Gap: C814.
    private static LookPreset ConvertLook(OutputLookDefinition look, IReadOnlyList<OutputFeedDefinition> feeds, LayerStackDefinition stack)
    {
        HashSet<string> audienceScreenIds = feeds
            .Select(feed => feed.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new LookPreset
        {
            Id = string.IsNullOrWhiteSpace(look.Id) ? "default" : look.Id,
            Name = string.IsNullOrWhiteSpace(look.Name) ? "Default" : look.Name,
            ScreenRoutes = look.Routes
                .Where(route => audienceScreenIds.Contains(route.FeedId))
                .Select(route => new ScreenLayerRouting
                {
                    ScreenId = route.FeedId,
                    Layers = BuildRoutes(route, stack),
                })
                .ToArray(),
            ClearGroups = look.ClearGroups
                .Select(clearGroup => new ClearGroup
                {
                    Id = clearGroup.Id,
                    Name = clearGroup.Name,
                    Layers = ClearGroupResolver.Resolve(clearGroup, stack).ToHashSet(),
                })
                .Where(static clearGroup => clearGroup.Layers.Count > 0)
                .ToArray(),
        };
    }

    private static LayerRoute[] BuildRoutes(OutputLookFeedRouting route, LayerStackDefinition stack) =>
        stack.VisualBottomToTop
            .Select(layer => new LayerRoute
            {
                Layer = layer.Id,
                IsEnabled = LookRouteResolver.IsVisible(route, layer),
                ThemeVariantId = LookRouteResolver.ThemeVariantFor(route, layer.Id),
                MaskId = LookRouteResolver.MaskFor(route, layer.Id),
            })
            .ToArray();

    private static bool IdEquals(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
