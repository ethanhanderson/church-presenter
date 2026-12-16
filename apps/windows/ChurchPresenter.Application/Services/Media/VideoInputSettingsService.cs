using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Configured video inputs on this computer. Each input has a stable logical id and a machine-local capture device (I103, I104, I144).
///
/// </summary>
public interface IVideoInputSettingsService
{
    /// <summary>Ensures: the configured inputs in the order they were added; never null; empty before <see cref="LoadAsync"/>.</summary>
    IReadOnlyList<VideoInputBinding> Inputs { get; }

    /// <summary>Ensures: raised after a successful save of any add, rename, device change, or removal; not raised by <see cref="LoadAsync"/>.</summary>
    event EventHandler? Changed;

    /// <summary>Ensures: <see cref="Inputs"/> matches MachineState/DeviceBindings.json; a missing file gives an empty list.</summary>
    Task LoadAsync(CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="name"/> may be blank.
    /// Ensures: the new input has a new logical id "input-" plus 32 hex digits, never a device id (I103, I104), and no device.
    /// Ensures: the name is trimmed; a blank name becomes "Input N" where N is the first unused positive number.
    /// Ensures: persists to DeviceBindings only, then raises <see cref="Changed"/>.
    /// </summary>
    Task<VideoInputBinding> AddAsync(string name, CancellationToken ct);

    /// <summary>
    /// Ensures: trims the name; a blank name becomes "Input N"; the InputId never changes.
    /// Ensures: an unknown <paramref name="inputId"/> is a no-op and raises nothing.
    /// </summary>
    Task RenameAsync(string inputId, string name, CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="deviceId"/> is a Windows capture device id, or null for no device.
    /// Ensures: an unknown <paramref name="inputId"/> is a no-op; the id is stored in DeviceBindings only (I144).
    /// </summary>
    Task SetDeviceAsync(string inputId, string? deviceId, CancellationToken ct);

    /// <summary>
    /// Ensures: an unknown <paramref name="inputId"/> is a no-op.
    /// Ensures: a portable document that still names the removed InputId keeps it and shows Missing health (MED-028).
    /// </summary>
    Task RemoveAsync(string inputId, CancellationToken ct);
}

/// <summary><see cref="IVideoInputSettingsService"/> backed by <see cref="IMachineStateService"/> (DeviceBindings.json only).</summary>
public sealed class VideoInputSettingsService : IVideoInputSettingsService
{
    private const string DefaultNamePrefix = "Input ";

    private readonly IMachineStateService _machineState;
    // One writer at a time: each save writes the whole machine state, so overlapping saves could interleave.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<VideoInputBinding> _inputs = [];

    /// <summary>Requires: <paramref name="machineState"/> is not null.</summary>
    public VideoInputSettingsService(IMachineStateService machineState)
    {
        _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
    }

    /// <inheritdoc />
    public IReadOnlyList<VideoInputBinding> Inputs => _inputs;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _machineState.LoadAsync(ct).ConfigureAwait(false);
            _inputs = Snapshot();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<VideoInputBinding> AddAsync(string name, CancellationToken ct)
    {
        VideoInputBinding added = new() { InputId = "input-" + Guid.NewGuid().ToString("N"), DeviceId = null };
        await ChangeAsync(
            list =>
            {
                added.Name = ResolveName(name, list);
                list.Add(added);
                return true;
            },
            ct).ConfigureAwait(false);
        // A copy, so a caller edit cannot change the stored input.
        return Clone(added);
    }

    /// <inheritdoc />
    public Task RenameAsync(string inputId, string name, CancellationToken ct) =>
        ChangeAsync(
            list =>
            {
                VideoInputBinding? input = Find(list, inputId);
                if (input is null)
                    return false;
                // The input being renamed does not count as using its own "Input N" name.
                string resolved = ResolveName(name, list.Where(i => !ReferenceEquals(i, input)));
                if (resolved == input.Name)
                    return false;
                input.Name = resolved;
                return true;
            },
            ct);

    /// <inheritdoc />
    public Task SetDeviceAsync(string inputId, string? deviceId, CancellationToken ct) =>
        ChangeAsync(
            list =>
            {
                VideoInputBinding? input = Find(list, inputId);
                if (input is null || input.DeviceId == deviceId)
                    return false;
                input.DeviceId = deviceId;
                return true;
            },
            ct);

    /// <inheritdoc />
    public Task RemoveAsync(string inputId, CancellationToken ct) =>
        ChangeAsync(list => list.RemoveAll(i => i.InputId == inputId) > 0, ct);

    // Every mutation shares this path: edit the list, save, publish the snapshot, then raise Changed after the save.
    private async Task ChangeAsync(Func<List<VideoInputBinding>, bool> mutate, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            bool changed = false;
            _machineState.UpdateDeviceBindings(b => changed = mutate(b.VideoInputs));
            if (!changed)
                return;

            await _machineState.SaveAsync(ct).ConfigureAwait(false);
            _inputs = Snapshot();
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private IReadOnlyList<VideoInputBinding> Snapshot() =>
        [.. _machineState.DeviceBindings.VideoInputs.Select(Clone)];

    private static VideoInputBinding Clone(VideoInputBinding source) =>
        new() { InputId = source.InputId, Name = source.Name, DeviceId = source.DeviceId };

    private static VideoInputBinding? Find(List<VideoInputBinding> list, string inputId) =>
        list.Find(i => i.InputId == inputId);

    // A blank name becomes "Input N" for the first positive N that no other input uses.
    private static string ResolveName(string? name, IEnumerable<VideoInputBinding> others)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length > 0)
            return trimmed;

        HashSet<string> used = new(others.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
        int n = 1;
        while (used.Contains(DefaultNamePrefix + n))
            n++;
        return DefaultNamePrefix + n;
    }
}
