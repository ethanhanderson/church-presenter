using System.Collections.ObjectModel;

using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Audio;
using ChurchPresenter.Services.Media;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.ViewModels;

/// <summary>One row in an audio output picker. A null id means the Windows default device.</summary>
public sealed record AudioDeviceChoice(string? Id, string Label);

/// <summary>One row in a route picker: an output, or null for Off.</summary>
public sealed record AudioRouteChoice(AudioOutputId? Output, string Label);

/// <summary>One audio output on the Settings > Audio page. Ensures: the view model updates it in place; its controls call back into the owner.</summary>
public sealed partial class AudioOutputItem : ObservableObject
{
    private const string DefaultLabel = "Windows default";
    private const string MutedGlyph = "";
    private const string SoundGlyph = "";

    internal AudioSettingsViewModel? Owner { get; init; }

    /// <summary>Volume edits since the last save; the owner keeps the slider value until the save finishes.</summary>
    internal bool PendingVolume { get; set; }

    internal CancellationTokenSource? VolumeSave { get; set; }

    /// <summary>Logical output id.</summary>
    public AudioOutputId Id { get; init; }

    /// <summary>Id text for automation, such as "main" or "output-stage".</summary>
    public string IdText => Id.Value;

    /// <summary>True for the fixed Main output, which cannot be removed.</summary>
    public bool IsMain => Id.IsMain;

    /// <summary>True for every output except Main; the page shows Remove only then.</summary>
    public bool CanRemove => !Id.IsMain;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<AudioDeviceChoice> DeviceChoices { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeviceDescription))]
    public partial AudioDeviceChoice? SelectedDevice { get; set; }

    /// <summary>Volume in percent, 0 to 100.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeLabel))]
    public partial double VolumePercent { get; set; } = 100;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteGlyph))]
    public partial bool IsMuted { get; set; }

    /// <summary>The chosen device name, or "Windows default".</summary>
    public string DeviceDescription => SelectedDevice?.Label ?? DefaultLabel;

    /// <summary>Volume as a label, such as "80%".</summary>
    public string VolumeLabel => FormattableString.Invariant($"{VolumePercent:0}%");

    /// <summary>Icon of the mute button.</summary>
    public string MuteGlyph => IsMuted ? MutedGlyph : SoundGlyph;

    partial void OnSelectedDeviceChanged(AudioDeviceChoice? value) => Owner?.OnDeviceEdited(this, value);

    partial void OnVolumePercentChanged(double value) => Owner?.OnVolumeEdited(this);

    partial void OnIsMutedChanged(bool value) => Owner?.OnMuteEdited(this);

    /// <summary>Raises a change for every value the row's controls edit, so each control shows the stored value again.</summary>
    public void Resync()
    {
        OnPropertyChanged(nameof(SelectedDevice));
        OnPropertyChanged(nameof(VolumePercent));
        OnPropertyChanged(nameof(IsMuted));
    }
}

/// <summary>One audio source on the Routing list: the audio bin, or a layer that plays media.</summary>
public sealed partial class AudioRouteItem : ObservableObject
{
    internal AudioSettingsViewModel? Owner { get; init; }

    /// <summary>The layer, or the audio lane for the audio bin.</summary>
    public LayerId Layer { get; init; }

    /// <summary>True for the audio bin (the audio lane).</summary>
    public bool IsBinRoute { get; init; }

    /// <summary>Id text for automation: "audio" or the layer id.</summary>
    public string IdText => Layer.Value;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<AudioRouteChoice> Choices { get; set; } = [];

    [ObservableProperty]
    public partial AudioRouteChoice? Selected { get; set; }

    partial void OnSelectedChanged(AudioRouteChoice? value) => Owner?.OnRouteEdited(this, value);

    /// <summary>Raises a change for the picker value, so it shows the stored route again.</summary>
    public void Resync() => OnPropertyChanged(nameof(Selected));
}

/// <summary>
/// Settings > Audio: audio outputs (device, volume, mute), the route of each audio source, and the Inspector preview device (I144, I161).
/// Ensures: every routing edit goes through <see cref="IAudioRoutingService.ApplyEditAsync"/>; a refused edit or a service failure
/// becomes <see cref="ErrorMessage"/>, never an exception on the page. Ensures: a saved device that is not connected stays selectable,
/// so opening the page never clears the choice. Ensures: the lists follow the routing, device and layer stack services until <see cref="Detach"/>.
/// </summary>
public sealed partial class AudioSettingsViewModel : ObservableObject
{
    private const string DefaultLabel = "Windows default";
    private const string AudioBinName = "Audio bin";
    private const string AudioGlyph = "";
    private const string OffLabel = "Off";
    private const int VolumeSaveDelayMs = 150;

    private readonly IAudioOutputSettingsService _settings;
    private readonly IAudioRoutingService _routing;
    private readonly ILayerStackService _layers;
    private readonly IAudioOutputDeviceCatalog _catalog;
    private readonly ILogger<AudioSettingsViewModel> _logger;
    private IReadOnlyList<DeviceOption> _devices = [];
    private DispatcherQueue? _dispatcher;
    private bool _attached;

    /// <summary>Requires: all arguments are not null.</summary>
    public AudioSettingsViewModel(
        IAudioOutputSettingsService settings,
        IAudioRoutingService routing,
        ILayerStackService layers,
        IAudioOutputDeviceCatalog catalog,
        ILogger<AudioSettingsViewModel> logger)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _routing = routing ?? throw new ArgumentNullException(nameof(routing));
        _layers = layers ?? throw new ArgumentNullException(nameof(layers));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>The audio outputs, Main first.</summary>
    public ObservableCollection<AudioOutputItem> Outputs { get; } = [];

    /// <summary>The audio bin and every layer that plays media.</summary>
    public ObservableCollection<AudioRouteItem> Routes { get; } = [];

    /// <summary>Choices for the Inspector picker.</summary>
    public ObservableCollection<AudioDeviceChoice> InspectorChoices { get; } = [];

    [ObservableProperty]
    public partial AudioDeviceChoice? SelectedInspector { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagnostic))]
    public partial string DiagnosticMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanAddOutput { get; set; } = true;

    /// <summary>True when <see cref="ErrorMessage"/> has text; the page shows an error InfoBar.</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>True when the stored Audio.json is not used; the page shows a warning InfoBar.</summary>
    public bool HasDiagnostic => !string.IsNullOrEmpty(DiagnosticMessage);

    /// <summary>True while the view model writes stored values into rows; the row callbacks ignore control events then.</summary>
    public bool IsRefreshing { get; private set; }

    /// <summary>Ensures: lists the devices, fills the rows, and follows the services until <see cref="Detach"/>; a failure sets <see cref="ErrorMessage"/>.</summary>
    public async Task LoadAsync()
    {
        _dispatcher ??= DispatcherQueue.GetForCurrentThread();
        try
        {
            _devices = await _catalog.GetOutputDevicesAsync(CancellationToken.None);
            ErrorMessage = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Audio settings could not be loaded.");
            ErrorMessage = "Audio devices could not be loaded.";
        }

        if (!_attached)
        {
            _routing.Changed += OnServiceChanged;
            _settings.Changed += OnServiceChanged;
            _layers.Changed += OnLayersChanged;
            _attached = true;
        }

        Refresh();
    }

    /// <summary>Ensures: the view model stops listening. The page calls it when it unloads.</summary>
    public void Detach()
    {
        _routing.Changed -= OnServiceChanged;
        _settings.Changed -= OnServiceChanged;
        _layers.Changed -= OnLayersChanged;
        _attached = false;
    }

    /// <summary>Ensures: adds an output named "Output N" with the first number not in use; a refusal sets <see cref="ErrorMessage"/>.</summary>
    public async Task AddOutputAsync()
    {
        HashSet<string> names = new(_routing.Current.Outputs.Select(static output => output.Name), StringComparer.OrdinalIgnoreCase);
        int number = _routing.Current.Outputs.Count + 1;
        while (names.Contains($"Output {number}"))
            number++;

        string name = $"Output {number}";
        await ApplyAsync(routing => AudioRoutingEdits.AddOutput(routing, name));
    }

    /// <summary>Ensures: renames the output; a refusal sets <see cref="ErrorMessage"/> and the page shows the stored name.</summary>
    public Task RenameAsync(AudioOutputItem item, string name) =>
        ApplyAsync(routing => AudioRoutingEdits.RenameOutput(routing, item.Id, name));

    /// <summary>
    /// Ensures: removes the output; its sources move to Main. Main is refused. On success the output's machine-local
    /// device binding is removed too, so a later output that gets the same id starts on the Windows default.
    /// </summary>
    public async Task RemoveAsync(AudioOutputItem item)
    {
        if (!await ApplyAsync(routing => AudioRoutingEdits.RemoveOutput(routing, item.Id)))
            return;

        await SaveAsync(() => _settings.SetOutputDeviceAsync(item.Id, null, CancellationToken.None), "The audio device choice could not be saved.");
    }

    internal void OnDeviceEdited(AudioOutputItem item, AudioDeviceChoice? choice)
    {
        if (IsRefreshing || choice is null)
            return;

        _ = SaveAsync(() => _settings.SetOutputDeviceAsync(item.Id, choice.Id, CancellationToken.None), "The audio device choice could not be saved.");
    }

    internal void OnMuteEdited(AudioOutputItem item)
    {
        if (IsRefreshing)
            return;

        try
        {
            _routing.SetMuted(item.Id, item.IsMuted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The mute state could not be changed.");
            ErrorMessage = "The mute state could not be changed.";
        }
    }

    internal void OnVolumeEdited(AudioOutputItem item)
    {
        if (IsRefreshing)
            return;

        item.PendingVolume = true;
        item.VolumeSave?.Cancel();
        CancellationTokenSource source = new();
        item.VolumeSave = source;
        _ = SaveVolumeAsync(item, source);
    }

    internal void OnRouteEdited(AudioRouteItem item, AudioRouteChoice? choice)
    {
        if (IsRefreshing || choice is null)
            return;

        _ = ApplyAsync(routing => item.IsBinRoute
            ? AudioRoutingEdits.SetAudioBin(routing, choice.Output)
            : AudioRoutingEdits.SetLayerRoute(routing, item.Layer, choice.Output));
    }

    partial void OnSelectedInspectorChanged(AudioDeviceChoice? value)
    {
        if (!IsRefreshing && value is not null)
            _ = SaveAsync(() => _settings.SetInspectorDeviceAsync(value.Id, CancellationToken.None), "The audio device choice could not be saved.");
    }

    private async Task SaveVolumeAsync(AudioOutputItem item, CancellationTokenSource source)
    {
        try
        {
            await Task.Delay(VolumeSaveDelayMs, source.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        double volume = Math.Clamp(item.VolumePercent / 100d, 0d, 1d);
        await ApplyAsync(routing => AudioRoutingEdits.SetVolume(routing, item.Id, volume));
        if (ReferenceEquals(item.VolumeSave, source))
        {
            item.PendingVolume = false;
            Refresh();
        }
    }

    private async Task<bool> ApplyAsync(Func<AudioRoutingDefinition, AudioRoutingResult> edit)
    {
        try
        {
            AudioRoutingResult result = await _routing.ApplyEditAsync(edit);
            if (result.IsSuccess)
            {
                ErrorMessage = string.Empty;
                return true;
            }

            ErrorMessage = result.Error?.Message ?? "The audio change could not be saved.";
            Refresh();
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The audio change could not be saved.");
            ErrorMessage = "The audio change could not be saved.";
            Refresh();
            return false;
        }
    }

    private async Task SaveAsync(Func<Task> save, string failure)
    {
        try
        {
            await save();
            ErrorMessage = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "{Failure}", failure);
            ErrorMessage = failure;
        }
    }

    private void OnServiceChanged(object? sender, EventArgs e) => Post();

    private void OnLayersChanged(object? sender, LayerStackChangedEventArgs e) => Post();

    private void Post()
    {
        DispatcherQueue? queue = _dispatcher;
        if (queue is null || queue.HasThreadAccess)
            Refresh();
        else
            queue.TryEnqueue(() => Refresh());
    }

    // ── Rows ─────────────────────────────────────────────────────────────────

    /// <summary>Ensures: every list, picker and message shows the stored routing, devices and layers; an existing row keeps its object.</summary>
    public void Refresh()
    {
        IsRefreshing = true;
        try
        {
            AudioRoutingDefinition routing = _routing.Current;
            RefreshOutputs(routing);
            RefreshRoutes(routing);
            RefreshInspector();
            CanAddOutput = routing.Outputs.Count < AudioRoutingDefinition.MaxOutputs;
            DiagnosticMessage = _routing.Diagnostic ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Audio settings could not be refreshed.");
            ErrorMessage = "Audio settings could not be shown.";
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    private void RefreshOutputs(AudioRoutingDefinition routing)
    {
        for (int index = 0; index < routing.Outputs.Count; index++)
        {
            AudioOutputDefinition definition = routing.Outputs[index];
            int at = IndexOfOutput(definition.Id);
            if (at < 0)
            {
                AudioOutputItem added = new() { Id = definition.Id, Owner = this };
                FillOutput(added, definition);
                Outputs.Insert(index, added);
                continue;
            }

            if (at != index)
                Outputs.Move(at, index);

            FillOutput(Outputs[index], definition);
        }

        while (Outputs.Count > routing.Outputs.Count)
            Outputs.RemoveAt(Outputs.Count - 1);
    }

    private int IndexOfOutput(AudioOutputId id)
    {
        for (int i = 0; i < Outputs.Count; i++)
        {
            if (Outputs[i].Id == id)
                return i;
        }

        return -1;
    }

    private void FillOutput(AudioOutputItem item, AudioOutputDefinition definition)
    {
        item.Name = definition.Name;
        if (!item.PendingVolume)
            item.VolumePercent = Math.Round(definition.Volume * 100);

        item.IsMuted = _routing.IsMuted(definition.Id);
        string? saved = _settings.Current.DeviceFor(definition.Id);
        List<AudioDeviceChoice> choices = BuildDeviceChoices(saved);
        bool replaced = !item.DeviceChoices.SequenceEqual(choices);
        if (replaced)
            item.DeviceChoices = choices;

        item.SelectedDevice = FindDevice(item.DeviceChoices, saved);

        // A new list clears the ComboBox selection, but an equal record raises no change, so the picker would show nothing.
        if (replaced)
            item.Resync();
    }

    private void RefreshInspector()
    {
        string? saved = _settings.Current.InspectorDeviceId;
        List<AudioDeviceChoice> choices = BuildDeviceChoices(saved);
        if (!InspectorChoices.SequenceEqual(choices))
        {
            InspectorChoices.Clear();
            foreach (AudioDeviceChoice choice in choices)
                InspectorChoices.Add(choice);
        }

        SelectedInspector = FindDevice(InspectorChoices, saved);
    }

    private List<AudioDeviceChoice> BuildDeviceChoices(string? savedId)
    {
        List<AudioDeviceChoice> choices = [new AudioDeviceChoice(null, DefaultLabel)];
        foreach (DeviceOption device in _devices)
            choices.Add(new AudioDeviceChoice(device.Id, device.IsSystemDefault ? $"{device.Name} (default)" : device.Name));

        if (!string.IsNullOrEmpty(savedId) && FindDevice(choices, savedId)?.Id is null)
            choices.Add(new AudioDeviceChoice(savedId, "Device not connected"));

        return choices;
    }

    private static AudioDeviceChoice? FindDevice(IEnumerable<AudioDeviceChoice> choices, string? id) =>
        choices.FirstOrDefault(choice => string.Equals(choice.Id, id, StringComparison.OrdinalIgnoreCase));

    private void RefreshRoutes(AudioRoutingDefinition routing)
    {
        List<(LayerId Id, string Name, string Glyph, bool IsBin)> sources = [(new LayerId(BuiltInLayerIds.Audio), AudioBinName, AudioGlyph, true)];
        foreach (LayerDefinition layer in _layers.Current.VisualBottomToTop.Reverse())
        {
            if (layer.IsVisual && (layer.Accepts & (LayerContentKinds.Media | LayerContentKinds.Image)) != 0)
                sources.Add((layer.Id, layer.Name, LayerGlyphs.For(layer), false));
        }

        if (!Routes.Select(static item => item.Layer).SequenceEqual(sources.Select(static source => source.Id)))
        {
            Routes.Clear();
            foreach (var source in sources)
                Routes.Add(new AudioRouteItem { Layer = source.Id, IsBinRoute = source.IsBin, Owner = this });
        }

        List<AudioRouteChoice> choices = [.. routing.Outputs.Select(static output => new AudioRouteChoice(output.Id, output.Name)), new AudioRouteChoice(null, OffLabel)];
        for (int i = 0; i < sources.Count; i++)
            FillRoute(Routes[i], sources[i].Name, sources[i].Glyph, choices, routing);
    }

    private static void FillRoute(AudioRouteItem item, string name, string glyph, List<AudioRouteChoice> choices, AudioRoutingDefinition routing)
    {
        item.Name = name;
        item.Glyph = glyph;
        bool replaced = !item.Choices.SequenceEqual(choices);
        if (replaced)
            item.Choices = choices;

        AudioOutputId? target = item.IsBinRoute
            ? routing.AudioBin
            : routing.LayerRoutes.TryGetValue(item.Layer, out AudioOutputId? stored) ? stored : AudioOutputId.Main;
        item.Selected = item.Choices.FirstOrDefault(choice => choice.Output == target);
        if (replaced)
            item.Resync();
    }
}
