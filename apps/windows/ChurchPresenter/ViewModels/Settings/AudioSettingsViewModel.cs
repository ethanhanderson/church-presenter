using System.Collections.ObjectModel;

using ChurchPresenter.Services.Media;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.ViewModels;

/// <summary>One row in an audio output picker. A null id means the Windows default device.</summary>
public sealed record AudioDeviceChoice(string? Id, string Label);

/// <summary>
/// Settings > Audio: the Main output device and the Inspector preview device (I144).
/// Ensures: a service failure becomes <see cref="ErrorMessage"/>, never an exception on the page.
/// Ensures: a saved device that is not connected stays selectable, so opening the page never clears the choice.
/// </summary>
public sealed partial class AudioSettingsViewModel : ObservableObject
{
    private const string DefaultLabel = "Windows default";

    private readonly IAudioOutputSettingsService _settings;
    private readonly IAudioOutputDeviceCatalog _catalog;
    private readonly ILogger<AudioSettingsViewModel> _logger;
    private bool _loading;

    [ObservableProperty]
    public partial AudioDeviceChoice? SelectedMain { get; set; }

    [ObservableProperty]
    public partial AudioDeviceChoice? SelectedInspector { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>Requires: all arguments are not null.</summary>
    public AudioSettingsViewModel(
        IAudioOutputSettingsService settings,
        IAudioOutputDeviceCatalog catalog,
        ILogger<AudioSettingsViewModel> logger)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Choices for the Main output picker.</summary>
    public ObservableCollection<AudioDeviceChoice> MainChoices { get; } = [];

    /// <summary>Choices for the Inspector picker.</summary>
    public ObservableCollection<AudioDeviceChoice> InspectorChoices { get; } = [];

    /// <summary>True when <see cref="ErrorMessage"/> has text; the page shows an error InfoBar.</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Ensures: lists the devices and selects the saved choice; a failure sets <see cref="ErrorMessage"/>.</summary>
    public async Task LoadAsync()
    {
        _loading = true;
        try
        {
            IReadOnlyList<DeviceOption> devices = await _catalog.GetOutputDevicesAsync(CancellationToken.None);
            AudioOutputSelection current = _settings.Current;
            Fill(MainChoices, devices, current.MainDeviceId);
            Fill(InspectorChoices, devices, current.InspectorDeviceId);
            SelectedMain = Find(MainChoices, current.MainDeviceId);
            SelectedInspector = Find(InspectorChoices, current.InspectorDeviceId);
            ErrorMessage = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Audio settings could not be loaded.");
            ErrorMessage = "Audio devices could not be loaded.";
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnSelectedMainChanged(AudioDeviceChoice? value)
    {
        if (!_loading && value is not null)
            _ = SaveAsync(() => _settings.SetMainDeviceAsync(value.Id, CancellationToken.None));
    }

    partial void OnSelectedInspectorChanged(AudioDeviceChoice? value)
    {
        if (!_loading && value is not null)
            _ = SaveAsync(() => _settings.SetInspectorDeviceAsync(value.Id, CancellationToken.None));
    }

    private async Task SaveAsync(Func<Task> save)
    {
        try
        {
            await save();
            ErrorMessage = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The audio device choice could not be saved.");
            ErrorMessage = "The audio device choice could not be saved.";
        }
    }

    private static void Fill(ObservableCollection<AudioDeviceChoice> target, IReadOnlyList<DeviceOption> devices, string? savedId)
    {
        target.Clear();
        target.Add(new AudioDeviceChoice(null, DefaultLabel));
        foreach (DeviceOption device in devices)
            target.Add(new AudioDeviceChoice(device.Id, device.IsSystemDefault ? $"{device.Name} (default)" : device.Name));

        if (!string.IsNullOrEmpty(savedId) && Find(target, savedId)?.Id is null)
            target.Add(new AudioDeviceChoice(savedId, "Device not connected"));
    }

    private static AudioDeviceChoice? Find(ObservableCollection<AudioDeviceChoice> choices, string? id) =>
        choices.FirstOrDefault(choice => string.Equals(choice.Id, id, StringComparison.OrdinalIgnoreCase));
}
