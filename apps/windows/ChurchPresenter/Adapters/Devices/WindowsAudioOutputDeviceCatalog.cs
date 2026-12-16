using ChurchPresenter.Services.Media;

using Microsoft.Extensions.Logging;

using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace ChurchPresenter.Adapters.Devices;

/// <summary>
/// Windows implementation of <see cref="IAudioOutputDeviceCatalog"/>.
/// Ensures: lists devices from <c>Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(DeviceClass.AudioRender)</c>; enabled devices only.
/// Ensures: the option whose id equals <c>MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default)</c> has IsSystemDefault = true.
/// Ensures: an enumeration failure gives an empty list and a logged diagnostic, never an exception to the caller.
/// </summary>
internal sealed class WindowsAudioOutputDeviceCatalog(ILogger<WindowsAudioOutputDeviceCatalog> logger) : IAudioOutputDeviceCatalog
{
    private readonly ILogger<WindowsAudioOutputDeviceCatalog> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeviceOption>> GetOutputDevicesAsync(CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            DeviceInformationCollection found = await DeviceInformation.FindAllAsync(DeviceClass.AudioRender).AsTask(ct).ConfigureAwait(false);
            string defaultId = ReadDefaultRenderId();
            return found
                .Where(static device => device.IsEnabled)
                .Select(device => new DeviceOption(device.Id, device.Name, string.Equals(device.Id, defaultId, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The Settings page must still open on a machine with a broken audio stack.
            _logger.LogWarning(ex, "Audio output devices could not be listed; showing none.");
            return [];
        }
    }

    // A missing default render id is not an error: no option is then marked as the default.
    private string ReadDefaultRenderId()
    {
        try
        {
            return MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default) ?? string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "The default audio render device id could not be read.");
            return string.Empty;
        }
    }
}
