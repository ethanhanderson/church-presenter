using System.Collections.ObjectModel;

using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Media;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.ViewModels;

/// <summary>One row in a capture device picker. A null id means no device.</summary>
public sealed record VideoDeviceChoice(string? Id, string Label);

/// <summary>One configured video input as the Inputs page shows it.</summary>
public sealed partial class VideoInputItem : ObservableObject
{
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial VideoDeviceChoice? SelectedDevice { get; set; }

    /// <summary>Stable logical id; never a device id (I103).</summary>
    public required string InputId { get; init; }

    /// <summary>Choices for this input: no device, the connected capture devices, and its saved device when that is missing.</summary>
    public ObservableCollection<VideoDeviceChoice> Devices { get; } = [];
}

/// <summary>
/// Settings > Inputs: add, rename, bind, and remove video inputs (I103, I144).
/// Ensures: items are updated in place by InputId, so an open expander stays open after an edit.
/// Ensures: a service failure becomes <see cref="ErrorMessage"/>, never an exception on the page.
/// </summary>
public sealed partial class VideoInputsSettingsViewModel : ObservableObject
{
    private static readonly VideoDeviceChoice NoDevice = new(null, "No device");

    private readonly IVideoInputSettingsService _settings;
    private readonly IVideoCaptureDeviceCatalog _catalog;
    private readonly ILogger<VideoInputsSettingsViewModel> _logger;
    private IReadOnlyList<DeviceOption> _devices = [];
    private bool _syncing;

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>Requires: all arguments are not null.</summary>
    public VideoInputsSettingsViewModel(
        IVideoInputSettingsService settings,
        IVideoCaptureDeviceCatalog catalog,
        ILogger<VideoInputsSettingsViewModel> logger)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>The configured inputs in the order they were added.</summary>
    public ObservableCollection<VideoInputItem> Inputs { get; } = [];

    /// <summary>Visible when no input is configured.</summary>
    public Visibility EmptyVisibility => Inputs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>True when <see cref="ErrorMessage"/> has text; the page shows an error InfoBar.</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    /// <summary>Ensures: lists the capture devices again and updates every input. Used by the page load and by Refresh devices.</summary>
    public Task RefreshAsync() => RunAsync(async () =>
    {
        _devices = await _catalog.GetCaptureDevicesAsync(CancellationToken.None);
        Sync();
    }, "Video inputs could not be loaded.");

    /// <summary>Ensures: adds one input with a default name and no device.</summary>
    public Task AddAsync() => RunAsync(async () =>
    {
        await _settings.AddAsync(string.Empty, CancellationToken.None);
        Sync();
    }, "The input could not be added.");

    /// <summary>Ensures: renames the input; a blank name becomes the next "Input N".</summary>
    public Task RenameAsync(VideoInputItem item, string name) => RunAsync(async () =>
    {
        await _settings.RenameAsync(item.InputId, name, CancellationToken.None);
        Sync();
    }, "The input could not be renamed.");

    /// <summary>Ensures: removes the input.</summary>
    public Task RemoveAsync(VideoInputItem item) => RunAsync(async () =>
    {
        await _settings.RemoveAsync(item.InputId, CancellationToken.None);
        Sync();
    }, "The input could not be removed.");

    /// <summary>Ensures: stores the chosen device for the input. Called when the operator picks a device.</summary>
    public Task SetDeviceAsync(VideoInputItem item, VideoDeviceChoice? choice)
    {
        if (_syncing || choice is null)
            return Task.CompletedTask;

        return RunAsync(async () =>
        {
            await _settings.SetDeviceAsync(item.InputId, choice.Id, CancellationToken.None);
            Sync();
        }, "The device could not be saved.");
    }

    private async Task RunAsync(Func<Task> action, string failureText)
    {
        try
        {
            await action();
            ErrorMessage = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "{Failure}", failureText);
            ErrorMessage = failureText;
        }
    }

    private void Sync()
    {
        _syncing = true;
        try
        {
            IReadOnlyList<VideoInputBinding> current = _settings.Inputs;
            RemoveGone(current);
            for (int i = 0; i < current.Count; i++)
                Place(current[i], i);
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(EmptyVisibility));
    }

    private void RemoveGone(IReadOnlyList<VideoInputBinding> current)
    {
        HashSet<string> ids = current.Select(static input => input.InputId).ToHashSet(StringComparer.Ordinal);
        for (int i = Inputs.Count - 1; i >= 0; i--)
        {
            if (!ids.Contains(Inputs[i].InputId))
                Inputs.RemoveAt(i);
        }
    }

    private void Place(VideoInputBinding binding, int index)
    {
        VideoInputItem? item = Inputs.FirstOrDefault(existing => existing.InputId == binding.InputId);
        if (item is null)
        {
            item = new VideoInputItem { InputId = binding.InputId };
            Inputs.Insert(Math.Min(index, Inputs.Count), item);
        }

        Update(item, binding);
    }

    private void Update(VideoInputItem item, VideoInputBinding binding)
    {
        item.Name = binding.Name;
        item.Devices.Clear();
        item.Devices.Add(NoDevice);
        foreach (DeviceOption device in _devices)
            item.Devices.Add(new VideoDeviceChoice(device.Id, device.Name));

        VideoDeviceChoice? selected = NoDevice;
        string description = "No device";
        if (!string.IsNullOrEmpty(binding.DeviceId))
        {
            selected = item.Devices.FirstOrDefault(choice => string.Equals(choice.Id, binding.DeviceId, StringComparison.OrdinalIgnoreCase));
            if (selected is null)
            {
                // Keep the saved id selectable so a missing camera is not forgotten (MED-028).
                selected = new VideoDeviceChoice(binding.DeviceId, "Device not connected");
                item.Devices.Add(selected);
            }

            description = selected.Label;
        }

        item.Description = description;
        item.SelectedDevice = selected;
    }
}
