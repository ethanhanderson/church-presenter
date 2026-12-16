using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="TakePlaylistItemAction"/>: takes a playlist row live through <see cref="IPlaylistItemTakeService"/> with the run source and correlation id (I162).
/// PlaylistNotFound, ItemNotFound, and NoLiveRow fail with UnknownReference; InvalidRequest with InvalidParameter; ActivationFailed with DispatchFailed. Gap: C816.
/// </summary>
public sealed class TakePlaylistItemMacroHandler(IPlaylistItemTakeService take) : IMacroEffectHandler
{
    private readonly IPlaylistItemTakeService _take = take ?? throw new ArgumentNullException(nameof(take));

    /// <inheritdoc />
    public Type ActionType => typeof(TakePlaylistItemAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        var item = action as TakePlaylistItemAction;
        MacroValidationResult playlist = MacroHandlerSupport.CheckId(item?.PlaylistId, "playlistId");
        if (!playlist.IsValid)
            return playlist;

        if ((item!.ItemId is null) == (item.Step is null))
            return MacroHandlerSupport.Invalid("itemId", "Choose a playlist item or a step, not both.");

        return MacroHandlerSupport.CheckOptionalId(item.ItemId, "itemId");
    }

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => RunAsync((TakePlaylistItemAction)action, context));

    private async Task<MacroStepResult> RunAsync(TakePlaylistItemAction item, MacroRunContext context)
    {
        var request = new PlaylistItemTakeRequest(item.PlaylistId, item.ItemId, item.Step, context.Source, context.CorrelationId);
        PlaylistItemTakeResult result = await _take.TakeAsync(request, context.CancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
            return MacroHandlerSupport.Succeeded(item, context);

        return MacroHandlerSupport.Failed(item, context, MapError(result.Error), result.Message ?? $"playlist take failed: {result.Error}");
    }

    private static MacroStepError MapError(PlaylistItemTakeError error) => error switch
    {
        PlaylistItemTakeError.InvalidRequest => MacroStepError.InvalidParameter,
        PlaylistItemTakeError.PlaylistNotFound or PlaylistItemTakeError.ItemNotFound or PlaylistItemTakeError.NoLiveRow => MacroStepError.UnknownReference,
        _ => MacroStepError.DispatchFailed,
    };
}
