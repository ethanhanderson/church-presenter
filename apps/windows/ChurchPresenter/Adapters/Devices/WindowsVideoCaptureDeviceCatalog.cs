using ChurchPresenter.Services.Media;

using Microsoft.Extensions.Logging;

using Windows.Devices.Enumeration;

namespace ChurchPresenter.Adapters.Devices;

/// <summary>
/// Windows implementation of <see cref="IVideoCaptureDeviceCatalog"/>.
/// Ensures: lists devices from <c>Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(DeviceClass.VideoCapture)</c>; enabled devices only.
/// Ensures: IsSystemDefault is false for every option.
/// Ensures: an enumeration failure gives an empty list and a logged diagnostic, never an exception to the caller.
/// </summary>
internal sealed class WindowsVideoCaptureDeviceCatalog(ILogger<WindowsVideoCaptureDeviceCatalog> logger) : IVideoCaptureDeviceCatalog
{
    private readonly ILogger<WindowsVideoCaptureDeviceCatalog> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeviceOption>> GetCaptureDevicesAsync(CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            DeviceInformationCollection found = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture).AsTask(ct).ConfigureAwait(false);
            return found
                .Where(static device => device.IsEnabled)
                .Select(static device => new DeviceOption(device.Id, device.Name, false))
                .ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A missing camera stack must not stop the Inputs page; the list is then empty.
            _logger.LogWarning(ex, "Video capture devices could not be listed; showing none.");
            return [];
        }
    }
}
