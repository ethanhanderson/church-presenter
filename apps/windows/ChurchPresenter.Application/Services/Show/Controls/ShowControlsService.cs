using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.Services.Show.Controls;

/// <inheritdoc />
public sealed class ShowControlsService(
    ISharedConfigService sharedConfig,
    ISettingsService settings,
    IMediaLibraryService mediaLibrary,
    ICuePreparationService cuePreparation,
    ICueDispatcher cueDispatcher,
    ILiveSessionQueryService liveSessionQuery,
    CuePipelineRuntime runtime,
    IOutputTopologyService topology,
    IStageLayoutRegistryService stageLayouts,
    IMacroDeferredEffects deferredEffects,
    IShowControlCommandBuilder commandBuilder) : IShowControlsService
{
    private readonly ISharedConfigService _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly ISettingsService _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly IMediaLibraryService _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
    private readonly ICuePreparationService _cuePreparation = cuePreparation ?? throw new ArgumentNullException(nameof(cuePreparation));
    private readonly ICueDispatcher _cueDispatcher = cueDispatcher ?? throw new ArgumentNullException(nameof(cueDispatcher));
    private readonly ILiveSessionQueryService _liveSessionQuery = liveSessionQuery ?? throw new ArgumentNullException(nameof(liveSessionQuery));
    private readonly CuePipelineRuntime _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    private readonly IOutputTopologyService _topology = topology ?? throw new ArgumentNullException(nameof(topology));
    private readonly IStageLayoutRegistryService _stageLayouts = stageLayouts ?? throw new ArgumentNullException(nameof(stageLayouts));
    private readonly IMacroDeferredEffects _deferredEffects = deferredEffects ?? throw new ArgumentNullException(nameof(deferredEffects));
    private readonly IShowControlCommandBuilder _commandBuilder = commandBuilder ?? throw new ArgumentNullException(nameof(commandBuilder));

    private static LiveCommandSource OperatorSource { get; } = new() { Kind = LiveCommandSourceKind.Operator };

    /// <inheritdoc />
    public async Task<ShowControlsSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        await _settings.LoadAsync().ConfigureAwait(false);

        IReadOnlyList<MediaPlaylistManifest> mediaPlaylists = await _mediaLibrary.GetPlaylistsAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<MediaLibraryItem> rootItems = await _mediaLibrary.GetRootItemsAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, StageLayout> layouts = _stageLayouts.GetLayouts().ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        LiveSessionQuerySnapshot live = _liveSessionQuery.Current;
        GeneratedStateSnapshot generated = _runtime.Snapshot.SessionState.GeneratedState;

        return new ShowControlsSnapshot
        {
            AudioPlaylists = ProjectAudioPlaylists(mediaPlaylists),
            AudioItems = ProjectAudioItems(rootItems, mediaPlaylists),
            StageScreens = ProjectStageScreens(live, _runtime.Snapshot, layouts),
            StageLayouts = layouts.Values
                .OrderBy(static layout => layout.Name, StringComparer.OrdinalIgnoreCase)
                .Select(static layout => new ShowStageLayoutPanelItem
                {
                    Id = layout.Id,
                    Name = string.IsNullOrWhiteSpace(layout.Name) ? layout.Id : layout.Name,
                    ElementCount = layout.Elements.Count,
                })
                .ToArray(),
            Timers = _settings.Settings.Show.Timers
                .OrderBy(static timer => timer.Name, StringComparer.OrdinalIgnoreCase)
                .Select(timer => ProjectTimer(timer, generated))
                .ToArray(),
            Messages = _sharedConfig.Show.Messages
                .OrderBy(static message => message.Name, StringComparer.OrdinalIgnoreCase)
                .Select(message => ProjectMessage(message, generated))
                .ToArray(),
            PropCollections = ProjectCollections(_sharedConfig.Show.PropCollections, _sharedConfig.Show.Props.Select(static prop => prop.CollectionId)),
            Props = _sharedConfig.Show.Props
                .OrderBy(static prop => prop.Name, StringComparer.OrdinalIgnoreCase)
                .Select(prop => ProjectProp(prop, generated))
                .ToArray(),
        };
    }

    /// <inheritdoc />
    public async Task<ShowAudioPlaylistDefinition> SaveAudioPlaylistAsync(ShowAudioPlaylistDefinition playlist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        ShowAudioPlaylistDefinition normalized = CloneAudioPlaylist(playlist);
        if (string.IsNullOrWhiteSpace(normalized.Id))
            normalized.Id = Guid.NewGuid().ToString("N");
        normalized.Name = NormalizeName(normalized.Name, "Audio Playlist");
        normalized.TransitionSeconds = Math.Max(0, normalized.TransitionSeconds);

        Upsert(_sharedConfig.Show.AudioPlaylists, normalized, static item => item.Id);
        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        return CloneAudioPlaylist(normalized);
    }

    /// <inheritdoc />
    public async Task<bool> TriggerAudioCueAsync(string cueId, double fadeInSeconds = 0.5, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cueId);
        MediaLibraryItem? found = await MediaBinCues.FindItemAsync(_mediaLibrary, cueId, cancellationToken).ConfigureAwait(false);
        if (found == null)
            return false;

        MediaLibraryItem item = MediaBinCues.ForAudioLane(found, fadeInSeconds);

        PreparedMediaCue? cue = _cuePreparation.PrepareMediaCue(item);
        if (cue == null)
            return false;

        _ = await _cueDispatcher.DispatchMediaCueAsync(cue, BuiltInLayerIds.For(BackendOutputLayerKind.Audio), cancellationToken: cancellationToken).ConfigureAwait(false);
        _ = await _cueDispatcher.ReleaseClearedLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Audio)], cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<ShowMessageDefinition> SaveMessageAsync(ShowMessageDefinition message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        ShowMessageDefinition normalized = CloneMessage(message);
        if (string.IsNullOrWhiteSpace(normalized.Id))
            normalized.Id = Guid.NewGuid().ToString("N");
        normalized.Name = NormalizeName(normalized.Name, "Message");
        normalized.Dismiss ??= new ShowMessageDismissDefinition();
        normalized.Tokens ??= new List<ShowMessageTokenDefinition>();
        Upsert(_sharedConfig.Show.Messages, normalized, static item => item.Id);
        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        return CloneMessage(normalized);
    }

    /// <inheritdoc />
    public async Task<bool> ShowMessageAsync(string messageId, IEnumerable<ShowMessageRuntimeTokenValue>? tokens = null, CancellationToken cancellationToken = default)
    {
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, string>? runtimeValues = null;
        if (tokens != null)
        {
            runtimeValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ShowMessageRuntimeTokenValue token in tokens)
                runtimeValues[token.TokenId] = token.Value;
        }

        LiveCommand? command = _commandBuilder.BuildMessage(messageId, runtimeValues, OperatorSource);
        if (command == null)
            return false;

        _ = await _cueDispatcher.DispatchAsync(command, cancellationToken).ConfigureAwait(false);
        _ = await _cueDispatcher.ReleaseClearedLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Messages)], cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> HideMessageAsync(string messageId, CancellationToken cancellationToken = default)
    {
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        LiveCommand? command = _commandBuilder.BuildHideMessage(messageId, OperatorSource);
        if (command == null)
            return false;

        _ = await _cueDispatcher.DispatchAsync(command, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<ShowPropDefinition> SavePropAsync(ShowPropDefinition prop, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prop);
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        ShowPropDefinition normalized = CloneProp(prop);
        if (string.IsNullOrWhiteSpace(normalized.Id))
            normalized.Id = Guid.NewGuid().ToString("N");
        normalized.Name = NormalizeName(normalized.Name, "Prop");
        normalized.Transition ??= new SlideTransition { Type = "dissolve", Duration = 300 };
        Upsert(_sharedConfig.Show.Props, normalized, static item => item.Id);
        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        return CloneProp(normalized);
    }

    /// <inheritdoc />
    public async Task<bool> TogglePropAsync(string propId, double dissolveSeconds = 0.3, CancellationToken cancellationToken = default)
    {
        await _sharedConfig.LoadAsync(cancellationToken).ConfigureAwait(false);
        ShowPropDefinition? prop = _sharedConfig.Show.Props.FirstOrDefault(item => IdEquals(item.Id, propId));
        if (prop == null)
            return false;

        if (string.IsNullOrWhiteSpace(prop.Id))
            prop.Id = Guid.NewGuid().ToString("N"); // A stored prop without an id still toggles; the builder finds a prop only by a non-blank id.

        _ = _deferredEffects.Cancel($"prop:{prop.Id}");
        bool currentlyVisible = _runtime.Snapshot.SessionState.GeneratedState.Props.TryGetValue(prop.Id, out OverlayContentState? live)
            && live.IsVisible;
        prop.Transition = new SlideTransition
        {
            Type = "dissolve",
            Duration = SecondsToMilliseconds(dissolveSeconds),
        };
        Upsert(_sharedConfig.Show.Props, prop, static item => item.Id);
        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);

        LiveCommand? command = _commandBuilder.BuildProp(prop.Id, !currentlyVisible, OperatorSource);
        if (command == null)
            return false;

        _ = await _cueDispatcher.DispatchAsync(command, cancellationToken).ConfigureAwait(false);
        if (!currentlyVisible)
            _ = await _cueDispatcher.ReleaseClearedLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Props)], cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> SetStageLayoutAsync(string screenId, string layoutId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(screenId) || string.IsNullOrWhiteSpace(layoutId))
            return false;

        DispatchReceipt receipt = await _cueDispatcher.SetStageLayoutAsync(screenId, layoutId, cancellationToken: cancellationToken).ConfigureAwait(false);
        return receipt.Succeeded;
    }

    /// <inheritdoc />
    public async Task<bool> SetStageMessageAsync(string text, bool visible, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DispatchReceipt receipt = await _cueDispatcher.DispatchAsync(
            _commandBuilder.BuildStageMessage(text, visible, OperatorSource),
            cancellationToken).ConfigureAwait(false);
        return receipt.Succeeded;
    }

    private IReadOnlyList<ShowAudioPlaylistPanelItem> ProjectAudioPlaylists(IReadOnlyList<MediaPlaylistManifest> mediaPlaylists)
    {
        List<ShowAudioPlaylistPanelItem> result = _sharedConfig.Show.AudioPlaylists
            .Select(playlist => new ShowAudioPlaylistPanelItem
            {
                Id = playlist.Id,
                Name = NormalizeName(playlist.Name, "Audio Playlist"),
                Count = playlist.ItemIds.Count,
                Shuffle = playlist.Shuffle,
                TransitionSeconds = playlist.TransitionSeconds,
            })
            .ToList();

        foreach (MediaPlaylistManifest playlist in mediaPlaylists)
        {
            int count = playlist.Items.Count(IsAudioItem);
            if (count == 0 || result.Any(existing => IdEquals(existing.Id, playlist.Id)))
                continue;

            result.Add(new ShowAudioPlaylistPanelItem
            {
                Id = playlist.Id,
                Name = playlist.Name,
                Count = count,
                TransitionSeconds = 0.5,
            });
        }

        return result.OrderBy(static item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private IReadOnlyList<ShowAudioCuePanelItem> ProjectAudioItems(
        IReadOnlyList<MediaLibraryItem> rootItems,
        IReadOnlyList<MediaPlaylistManifest> mediaPlaylists)
    {
        List<ShowAudioCuePanelItem> items = [];
        foreach (MediaLibraryItem item in rootItems.Where(IsAudioItem))
            items.Add(ProjectAudioItem(item, string.Empty));

        foreach (MediaPlaylistManifest playlist in mediaPlaylists)
        {
            foreach (MediaLibraryItem item in playlist.Items.Where(IsAudioItem))
                items.Add(ProjectAudioItem(item, playlist.Id));
        }

        return items
            .GroupBy(static item => string.Concat(item.PlaylistId, "::", item.Id), StringComparer.OrdinalIgnoreCase)
            .Select(static group => group.First())
            .OrderBy(static item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private ShowAudioCuePanelItem ProjectAudioItem(MediaLibraryItem item, string playlistId)
    {
        string resolvedPath = _mediaLibrary.ResolveStoredMediaPath(item.Path);
        string audioKind = (item.ExtensionData != null
                && item.ExtensionData.TryGetValue("audioKind", out System.Text.Json.JsonElement audioKindElement)
                && audioKindElement.ValueKind == System.Text.Json.JsonValueKind.String)
            ? audioKindElement.GetString() ?? "track"
            : item.Duration is < 10 ? "soundEffect" : "track";
        return new ShowAudioCuePanelItem
        {
            Id = item.Id,
            PlaylistId = playlistId,
            Name = string.IsNullOrWhiteSpace(item.Name) ? Path.GetFileNameWithoutExtension(item.Path) : item.Name,
            Path = item.Path,
            IsAvailable = !string.IsNullOrWhiteSpace(resolvedPath) && File.Exists(resolvedPath),
            AudioKind = audioKind,
            DurationLabel = item.Duration is double seconds && seconds > 0
                ? TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss")
                : string.Empty,
            FadeInSeconds = MillisecondsToSeconds(item.CueDefaults.Transition?.Duration ?? 500),
        };
    }

    private static IReadOnlyList<ShowCollectionPanelItem> ProjectCollections(
        IReadOnlyList<ShowControlCollectionDefinition> collections,
        IEnumerable<string?> assignedCollectionIds)
    {
        Dictionary<string, int> counts = assignedCollectionIds
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .Select(static id => id!.Trim())
            .GroupBy(static id => id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.OrdinalIgnoreCase);

        return collections
            .Where(static collection => !string.IsNullOrWhiteSpace(collection.Id))
            .OrderBy(static collection => collection.Name, StringComparer.OrdinalIgnoreCase)
            .Select(collection => new ShowCollectionPanelItem
            {
                Id = collection.Id,
                Name = NormalizeName(collection.Name, "Collection"),
                Count = counts.GetValueOrDefault(collection.Id),
            })
            .ToArray();
    }

    private static IReadOnlyList<ShowStageScreenPanelItem> ProjectStageScreens(
        LiveSessionQuerySnapshot live,
        ChurchPresenter.Backend.Pipeline.Routing.LiveSessionSnapshot pipelineSnapshot,
        IReadOnlyDictionary<string, StageLayout> layouts)
    {
        return pipelineSnapshot.SessionState.Screens.Values
            .Where(static screen => screen.Kind == OutputScreenKind.Stage)
            .OrderBy(static screen => screen.Name, StringComparer.OrdinalIgnoreCase)
            .Select(screen =>
            {
                pipelineSnapshot.SessionState.StageLayoutIdsByScreenId.TryGetValue(screen.Id, out string? layoutId);
                string layoutName = !string.IsNullOrWhiteSpace(layoutId) && layouts.TryGetValue(layoutId, out StageLayout? layout)
                    ? layout.Name
                    : "No layout";
                return new ShowStageScreenPanelItem
                {
                    ScreenId = screen.Id,
                    Name = screen.Name,
                    ActiveLayoutId = layoutId,
                    ActiveLayoutName = layoutName,
                    CommandMode = StageAudienceCommandMode.StageAndAudience,
                    HasResolvedFrame = live.ActiveLayers.Any(layer => layer.Layer.Value == BuiltInLayerIds.Slide && layer.IsLive),
                };
            })
            .ToArray();
    }

    private static ShowTimerPanelItem ProjectTimer(ShowTimerDefinition timer, GeneratedStateSnapshot generated)
    {
        generated.Timers.TryGetValue(timer.Id, out TimerSnapshot? snapshot);
        return new ShowTimerPanelItem
        {
            Id = timer.Id,
            Name = NormalizeName(timer.Name, "Timer"),
            Kind = ShowControlsModelHelpers.ParseTimerKind(timer.Kind),
            Status = snapshot?.Status ?? GeneratedTimerStatus.Stopped,
            Live = snapshot,
            DisplayValue = snapshot?.DisplayValue ?? FormatSeconds(timer.DurationSeconds),
            AllowsOverrun = timer.AllowsOverrun,
            DurationSeconds = timer.DurationSeconds,
        };
    }

    private static ShowMessagePanelItem ProjectMessage(ShowMessageDefinition message, GeneratedStateSnapshot generated)
    {
        generated.Messages.TryGetValue(message.Id, out OverlayContentState? live);
        return new ShowMessagePanelItem
        {
            Id = message.Id,
            Name = NormalizeName(message.Name, "Message"),
            Template = message.Template,
            Tokens = message.Tokens.ToArray(),
            IsVisible = live?.IsVisible ?? false,
            PreviewText = live?.Text ?? message.Template,
        };
    }

    private static ShowPropPanelItem ProjectProp(ShowPropDefinition prop, GeneratedStateSnapshot generated)
    {
        generated.Props.TryGetValue(prop.Id, out OverlayContentState? live);
        return new ShowPropPanelItem
        {
            Id = prop.Id,
            Name = NormalizeName(prop.Name, "Prop"),
            CollectionId = prop.CollectionId,
            AssetReference = prop.AssetReference,
            Text = prop.Text,
            IsVisible = live?.IsVisible ?? false,
            DissolveSeconds = MillisecondsToSeconds(prop.Transition?.Duration ?? 300),
        };
    }

    private static bool IsAudioItem(MediaLibraryItem item) =>

        string.Equals(item.Type, "audio", StringComparison.OrdinalIgnoreCase)
        || MediaInference.ResolveEffectiveMediaType(item.Type, item.Path).Equals("audio", StringComparison.OrdinalIgnoreCase);

    private static string FormatSeconds(int seconds) => FormatDuration(TimeSpan.FromSeconds(Math.Max(0, seconds)));

    private static string FormatDuration(TimeSpan duration) =>
        duration.TotalHours >= 1 ? duration.ToString(@"h\:mm\:ss") : duration.ToString(@"mm\:ss");

    private static int SecondsToMilliseconds(double seconds) =>
        (int)Math.Round(Math.Clamp(seconds, 0, 30) * 1000, MidpointRounding.AwayFromZero);

    private static double MillisecondsToSeconds(int milliseconds) =>
        Math.Round(Math.Clamp(milliseconds, 0, 30_000) / 1000d, 1, MidpointRounding.AwayFromZero);

    private static string NormalizeName(string? name, string fallback) =>
        string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();

    private static bool IdEquals(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static void Upsert<T>(IList<T> items, T item, Func<T, string> idSelector)
    {
        string id = idSelector(item);
        int index = Enumerable.Range(0, items.Count).FirstOrDefault(i => IdEquals(idSelector(items[i]), id), -1);
        if (index >= 0)
            items[index] = item;
        else
            items.Add(item);
    }

    private static ShowAudioPlaylistDefinition CloneAudioPlaylist(ShowAudioPlaylistDefinition playlist) =>
        new()
        {
            Id = playlist.Id,
            Name = playlist.Name,
            FolderId = playlist.FolderId,
            ItemIds = playlist.ItemIds.ToList(),
            Shuffle = playlist.Shuffle,
            TransitionSeconds = playlist.TransitionSeconds,
        };

    private static ShowMessageDefinition CloneMessage(ShowMessageDefinition message) =>
        new()
        {
            Id = message.Id,
            Name = message.Name,
            Template = message.Template,
            ThemeId = message.ThemeId,
            Transition = message.Transition,
            ClearGroupId = message.ClearGroupId,
            Dismiss = new ShowMessageDismissDefinition
            {
                Mode = message.Dismiss?.Mode ?? "manual",
                Seconds = message.Dismiss?.Seconds,
            },
            Tokens = message.Tokens.Select(static token => new ShowMessageTokenDefinition
            {
                Id = token.Id,
                Name = token.Name,
                Kind = token.Kind,
                SourceId = token.SourceId,
                DefaultValue = token.DefaultValue,
            }).ToList(),
        };

    private static ShowPropDefinition CloneProp(ShowPropDefinition prop) =>
        new()
        {
            Id = prop.Id,
            Name = prop.Name,
            CollectionId = prop.CollectionId,
            AssetReference = prop.AssetReference,
            Text = prop.Text,
            Transition = prop.Transition,
            AccentColor = prop.AccentColor,
            ClearGroupId = prop.ClearGroupId,
        };
}
