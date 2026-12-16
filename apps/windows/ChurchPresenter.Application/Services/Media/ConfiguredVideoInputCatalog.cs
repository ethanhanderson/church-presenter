using ChurchPresenter.Backend.Media;
using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// <see cref="ILiveVideoInputCatalog"/> over the configured inputs (USB and capture cards only).
/// Ensures: one <see cref="LiveVideoInput"/> per configured input, in configured order: InputId, DisplayName = Name,
/// SourceIdentifier = DeviceId, TransportKind = UsbCapture.
/// Ensures: Health is Missing when DeviceId is null or is not among the current capture devices; otherwise Ready (MED-028).
/// Ensures: a missing device never throws and the input stays listed; device ids come from machine state only (I103, I144).
/// </summary>
public sealed class ConfiguredVideoInputCatalog : ILiveVideoInputCatalog
{
    private readonly IVideoInputSettingsService _settings;
    private readonly IVideoCaptureDeviceCatalog _devices;

    /// <summary>Requires: both arguments are not null.</summary>
    public ConfiguredVideoInputCatalog(IVideoInputSettingsService settings, IVideoCaptureDeviceCatalog devices)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _devices = devices ?? throw new ArgumentNullException(nameof(devices));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LiveVideoInput>> GetInputsAsync(CancellationToken ct)
    {
        IReadOnlyList<VideoInputBinding> configured = _settings.Inputs;
        if (configured.Count == 0)
            return [];

        IReadOnlyList<DeviceOption> present = await _devices.GetCaptureDevicesAsync(ct).ConfigureAwait(false);
        HashSet<string> presentIds = new(present.Select(d => d.Id), StringComparer.Ordinal);

        // A missing device stays listed as Missing so a cue keeps showing and a take never throws (MED-028).
        return [.. configured.Select(input => new LiveVideoInput
        {
            InputId = input.InputId,
            DisplayName = input.Name,
            SourceIdentifier = input.DeviceId,
            TransportKind = LiveVideoTransportKind.UsbCapture,
            Health = input.DeviceId is not null && presentIds.Contains(input.DeviceId)
                ? LiveVideoInputHealth.Ready
                : LiveVideoInputHealth.Missing,
        })];
    }
}
