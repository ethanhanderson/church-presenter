using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Automation;

/// <summary>The lists that the macro editor's reference pickers show (C808).</summary>
public enum MacroReferenceKind
{
    /// <summary>Output layers (built-in slugs and <c>custom-*</c> ids).</summary>
    Layer,

    /// <summary>Clear groups of every stored Look.</summary>
    ClearGroup,

    /// <summary>Audience Looks.</summary>
    Look,

    /// <summary>Every logical screen.</summary>
    Screen,

    /// <summary>Logical screens of kind <c>stage</c>.</summary>
    StageScreen,

    /// <summary>Stage layouts.</summary>
    StageLayout,

    /// <summary>Configured timers.</summary>
    Timer,

    /// <summary>Configured messages.</summary>
    Message,

    /// <summary>Configured props.</summary>
    Prop,

    /// <summary>Audio Bin cues (the item ids of the Audio Bin playlists), then the other audio items of the media library snapshot (an audio cue plays any media library item).</summary>
    AudioCue,

    /// <summary>Media Bin items (the media library snapshot).</summary>
    MediaItem,

    /// <summary>Live video inputs.</summary>
    VideoInput,

    /// <summary>Library presentations, by content-relative path.</summary>
    Presentation,

    /// <summary>Playlists.</summary>
    Playlist,

    /// <summary>The rows of one playlist (the context id is the playlist id).</summary>
    PlaylistItem,

    /// <summary>Stored macros.</summary>
    Macro,

    /// <summary>The slides of one presentation, in document order (the context id is its content-relative path). The ids are the slide ids that <c>SlideRef.ById</c> takes.</summary>
    Slide,

    /// <summary>The token ids of one configured message (the context id is the message id), named by the token name.</summary>
    MessageToken,
}

/// <summary>One choice of a reference picker.</summary>
/// <param name="Id">The stored id.</param>
/// <param name="Name">The operator-facing name.</param>
public sealed record MacroReferenceOption(string Id, string Name);

/// <summary>
/// The choices of the macro editor's reference pickers (C808). Read-only: never writes, never dispatches (I167). Lives outside
/// <c>Services/Automation/Macros/</c> because it reads the shared configuration and the layer stack, as <see cref="MacroReferenceCatalog"/> does.
/// Ensures (all members): reads the current state on every call, except the media names, which <see cref="RefreshAsync"/> reads, and the slides of a
/// presentation, which <see cref="LoadAsync"/> reads off the calling thread and <see cref="RefreshAsync"/> drops (a slide list is a file read: neither the UI
/// thread nor a picker reload may repeat it); never throws;
/// one entry per id (case-insensitive, first wins), in source order; an option with no name shows its id.
/// </summary>
public interface IMacroReferenceOptions
{
    /// <summary>The choices of a kind. <paramref name="context"/> is the playlist id for <see cref="MacroReferenceKind.PlaylistItem"/>; other kinds ignore it.</summary>
    IReadOnlyList<MacroReferenceOption> List(MacroReferenceKind kind, string? context = null);

    /// <summary>
    /// Reads the choices of a kind that need a file read (<see cref="MacroReferenceKind.Slide"/>: the slides of the presentation at the path
    /// <paramref name="context"/>) off the calling thread. Until then <see cref="List"/> gives no slide. Ensures: true only when the list of that
    /// kind and context changed and <see cref="List"/> should be read again; a failed read stores nothing (the next call tries again); a read that
    /// a <see cref="RefreshAsync"/> overtook stores nothing; never throws; other kinds return false.
    /// </summary>
    Task<bool> LoadAsync(MacroReferenceKind kind, string? context, CancellationToken cancellationToken = default);

    /// <summary>Re-reads the media library names (Media Bin items and Audio Bin cue names) and drops the read slide lists. A failed media read keeps the previous names.</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}

/// <summary><see cref="IMacroReferenceOptions"/> over the shared configuration, the layer stack, the live inputs, the content catalog, the macro library, and the media library.</summary>
public sealed class MacroReferenceOptions(
    ISharedConfigService sharedConfig,
    ILayerStackService layerStack,
    ILiveInputCatalog liveInputs,
    ICatalogService catalog,
    IMacroLibraryService macros,
    IMediaLibraryService mediaLibrary,
    IPresentationDocumentService documents) : IMacroReferenceOptions
{
    private const string StageScreenKind = "stage";

    private readonly ISharedConfigService _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly ILayerStackService _layerStack = layerStack ?? throw new ArgumentNullException(nameof(layerStack));
    private readonly ILiveInputCatalog _liveInputs = liveInputs ?? throw new ArgumentNullException(nameof(liveInputs));
    private readonly ICatalogService _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IMacroLibraryService _macros = macros ?? throw new ArgumentNullException(nameof(macros));
    private readonly IMediaLibraryService _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
    private readonly IPresentationDocumentService _documents = documents ?? throw new ArgumentNullException(nameof(documents));
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<MacroReferenceOption>> _slides = new(StringComparer.OrdinalIgnoreCase);

    // RefreshAsync bumps it: a slide read that started before a refresh does not store its stale list.
    private int _slideGeneration;

    // Replaced as a whole by RefreshAsync; readers take the reference once.
    private volatile IReadOnlyList<MacroReferenceOption> _media = [];

    // The audio items of the media library, so an audio file that Add Media Action imported (C825) shows by name in the audio cue picker.
    private volatile IReadOnlyList<MacroReferenceOption> _audioMedia = [];

    /// <inheritdoc />
    public IReadOnlyList<MacroReferenceOption> List(MacroReferenceKind kind, string? context = null)
    {
        try
        {
            return Distinct(Read(kind, context));
        }
        catch (Exception)
        {
            // A configuration that is loading or half-read gives an empty list; the picker still shows the stored id.
            return [];
        }
    }

    /// <inheritdoc />
    public async Task<bool> LoadAsync(MacroReferenceKind kind, string? context, CancellationToken cancellationToken = default)
    {
        string key = SlideKey(context);
        if (kind != MacroReferenceKind.Slide || key.Length == 0 || _slides.ContainsKey(key))
            return false;

        int generation = Volatile.Read(ref _slideGeneration);
        try
        {
            IReadOnlyList<MacroReferenceOption> slides = await Task.Run(() => ReadSlides(key), cancellationToken).ConfigureAwait(false);
            return generation == Volatile.Read(ref _slideGeneration) && _slides.TryAdd(key, slides);
        }
        catch (Exception)
        {
            // A presentation that cannot be read (or a cancelled read) stores nothing: the picker shows the stored id, and the next load tries again.
            return false;
        }
    }

    /// <inheritdoc />
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _slideGeneration);
        _slides.Clear();
        try
        {
            List<MediaLibraryItem> items = [.. await _mediaLibrary.GetRootItemsAsync(cancellationToken).ConfigureAwait(false)];
            foreach (MediaPlaylistManifest playlist in await _mediaLibrary.GetPlaylistsAsync(cancellationToken).ConfigureAwait(false))
                items.AddRange(playlist.Items);

            _media = Distinct(items.Select(Option));
            _audioMedia = Distinct(items.Where(item => MacroPanelChoices.IsAudioMedia(item.Type)).Select(Option));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed read keeps the previous names; the picker still shows stored ids.
        }
    }

    private IEnumerable<MacroReferenceOption> Read(MacroReferenceKind kind, string? context) => kind switch
    {
        MacroReferenceKind.Layer => _layerStack.Current.VisualBottomToTop.Select(layer => Option(layer.Id.Value, layer.Name)),
        MacroReferenceKind.ClearGroup => _sharedConfig.Output.Looks.SelectMany(look => look.ClearGroups.Select(group => Option(group.Id, group.Name))),
        MacroReferenceKind.Look => _sharedConfig.Output.Looks.Select(look => Option(look.Id, look.Name)),
        MacroReferenceKind.Screen => Screens(stageOnly: false),
        MacroReferenceKind.StageScreen => Screens(stageOnly: true),
        MacroReferenceKind.StageLayout => _sharedConfig.Stage.Layouts.Select(layout => Option(layout.Id, layout.Name)),
        _ => ReadShow(kind, context),
    };

    private IEnumerable<MacroReferenceOption> ReadShow(MacroReferenceKind kind, string? context) => kind switch
    {
        MacroReferenceKind.Timer => _sharedConfig.Show.Timers.Select(timer => Option(timer.Id, timer.Name)),
        MacroReferenceKind.Message => _sharedConfig.Show.Messages.Select(message => Option(message.Id, message.Name)),
        MacroReferenceKind.Prop => _sharedConfig.Show.Props.Select(prop => Option(prop.Id, prop.Name)),
        MacroReferenceKind.AudioCue => AudioCues(),
        MacroReferenceKind.MediaItem => _media,
        _ => ReadContent(kind, context),
    };

    private IEnumerable<MacroReferenceOption> ReadContent(MacroReferenceKind kind, string? context) => kind switch
    {
        MacroReferenceKind.VideoInput => _liveInputs.List().Select(input => Option(input.Id, input.DisplayName)),
        MacroReferenceKind.Presentation => Catalog().Libraries.SelectMany(library => library.Presentations).Select(row => Option(row.Path, row.Title)),
        MacroReferenceKind.Playlist => Catalog().Playlists.Select(playlist => Option(playlist.Id, playlist.Name)),
        MacroReferenceKind.PlaylistItem => PlaylistRows(context),
        MacroReferenceKind.Macro => _macros.Current.Macros.Values.OrderBy(macro => macro.Name, StringComparer.OrdinalIgnoreCase).Select(macro => Option(macro.Id, macro.Name)),
        MacroReferenceKind.Slide => Slides(context),
        MacroReferenceKind.MessageToken => MessageTokens(context),
        _ => [],
    };

    private CatalogDto Catalog() => _catalog.Catalog ?? new CatalogDto();

    // Only what LoadAsync stored: List never reads a file.
    private IReadOnlyList<MacroReferenceOption> Slides(string? path) =>
        _slides.TryGetValue(SlideKey(path), out IReadOnlyList<MacroReferenceOption>? slides) ? slides : [];

    // One cache key per presentation however the path is written: trimmed, forward slashes, no leading or trailing slash (case-insensitive map).
    private static string SlideKey(string? path) => (path ?? string.Empty).Trim().Replace('\\', '/').Trim('/');

    // One option per slide in document order: "3. Verse 1" with the section label when the slide has one. Throws when the file cannot be read.
    private IReadOnlyList<MacroReferenceOption> ReadSlides(string path) =>
        [.. _documents.Open(path).Slides.Select((slide, index) => Option(slide.Id, SlideName(slide, index)))];

    private static string SlideName(SlideDto slide, int index)
    {
        string? label = string.IsNullOrWhiteSpace(slide.SectionLabel) ? slide.Section : slide.SectionLabel;
        return string.IsNullOrWhiteSpace(label) ? $"Slide {index + 1}" : $"{index + 1}. {label}";
    }

    private IEnumerable<MacroReferenceOption> MessageTokens(string? messageId) =>
        _sharedConfig.Show.Messages
            .FirstOrDefault(message => string.Equals(message.Id, messageId, StringComparison.OrdinalIgnoreCase))?
            .Tokens.Select(token => Option(token.Id, token.Name)) ?? [];

    private IEnumerable<MacroReferenceOption> Screens(bool stageOnly) =>
        _sharedConfig.Output.LogicalScreens
            .Where(screen => !stageOnly || string.Equals(screen.Kind, StageScreenKind, StringComparison.OrdinalIgnoreCase))
            .Select(screen => Option(screen.Id, screen.Name));

    // Audio Bin cues are media ids; their names come from the media snapshot when it has them.
    private IEnumerable<MacroReferenceOption> AudioCues()
    {
        Dictionary<string, string> names = _media.ToDictionary(option => option.Id, option => option.Name, StringComparer.OrdinalIgnoreCase);
        return _sharedConfig.Show.AudioPlaylists
            .SelectMany(playlist => playlist.ItemIds)
            .Select(id => Option(id, names.GetValueOrDefault(id)))
            .Concat(_audioMedia);
    }

    private IEnumerable<MacroReferenceOption> PlaylistRows(string? playlistId)
    {
        PlaylistDto? playlist = Catalog().Playlists.FirstOrDefault(candidate => string.Equals(candidate.Id, playlistId, StringComparison.OrdinalIgnoreCase));
        return (playlist?.Items ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.ItemId))
            .Select(row => Option(row.ItemId!, RowName(row)));
    }

    private static string RowName(PresentationRefDto row) =>
        !string.IsNullOrWhiteSpace(row.Title) ? row.Title : row.Label ?? row.Path;

    private static MacroReferenceOption Option(MediaLibraryItem item) => Option(item.Id, item.Name);

    private static MacroReferenceOption Option(string? id, string? name) =>
        new(id ?? string.Empty, string.IsNullOrWhiteSpace(name) ? id ?? string.Empty : name);

    private static IReadOnlyList<MacroReferenceOption> Distinct(IEnumerable<MacroReferenceOption> options) =>
        [.. options.Where(option => !string.IsNullOrWhiteSpace(option.Id)).DistinctBy(option => option.Id, StringComparer.OrdinalIgnoreCase)];
}
