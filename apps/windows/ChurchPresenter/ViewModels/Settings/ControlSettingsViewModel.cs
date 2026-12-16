using System.Collections.ObjectModel;

using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Settings › Control: the remote API and MIDI (C822). A thin adapter over <see cref="ControlSettingsEditing"/>: every save goes through
/// <see cref="IControlSettingsStore.UpdateAsync"/>, so the edit runs on the stored value inside the store's lock and a token the host wrote is
/// never lost. Ensures: while <see cref="IControlSettingsStore.ReadFailed"/> is true nothing is editable and nothing is written.
/// Ensures: store, listener status, port, and library events arrive off the UI thread and are marshalled; <see cref="Detach"/> removes every
/// handler and ends Learn. The host applies a save at once: the remote API host and the MIDI input service follow
/// <see cref="IControlSettingsStore.Changed"/>. The MIDI part is in <c>ControlSettingsViewModel.Midi.cs</c>.
/// </summary>
public sealed partial class ControlSettingsViewModel : ObservableObject
{
    private readonly IControlSettingsStore _store;
    private readonly IRemoteApiStatus _apiStatus;
    private readonly IMidiPortService _ports;
    private readonly IControlInputService _input;
    private readonly IMacroLibraryService _macros;
    private readonly ILogger<ControlSettingsViewModel> _logger;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private DispatcherQueue? _dispatcher;
    private ControlSettings? _lastSaved;
    private bool _attached;
    private bool _applying;

    /// <summary>Requires: all arguments are not null.</summary>
    public ControlSettingsViewModel(
        IControlSettingsStore store,
        IRemoteApiStatus apiStatus,
        IMidiPortService ports,
        IControlInputService input,
        IMacroLibraryService macros,
        ILogger<ControlSettingsViewModel> logger)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _apiStatus = apiStatus ?? throw new ArgumentNullException(nameof(apiStatus));
        _ports = ports ?? throw new ArgumentNullException(nameof(ports));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _macros = macros ?? throw new ArgumentNullException(nameof(macros));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    // ── State ────────────────────────────────────────────────────────────────

    /// <summary>True when the settings file exists and did not read: the page shows a notice and nothing is editable.</summary>
    [ObservableProperty]
    public partial bool IsReadFailed { get; set; }

    /// <summary>True after the first load when the file read.</summary>
    [ObservableProperty]
    public partial bool IsEditable { get; set; }

    /// <summary>The last refused edit or failed save; empty when there is none.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>True when <see cref="ErrorMessage"/> has text.</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>True while rows are rebuilt from settings: rows save nothing then.</summary>
    internal bool IsRebuilding { get; private set; }

    // ── Remote API ───────────────────────────────────────────────────────────

    [ObservableProperty]
    public partial bool ApiEnabled { get; set; }

    /// <summary>0 for Localhost, 1 for LAN (the RadioButtons order).</summary>
    [ObservableProperty]
    public partial int BindModeIndex { get; set; }

    /// <summary>True for LAN: the page shows <see cref="LanWarning"/>.</summary>
    public bool IsLan => BindModeIndex == 1;

    /// <summary>The plain LAN warning.</summary>
    public string LanWarning => ControlSettingsEditing.LanWarning;

    /// <summary>The HTTP port text. A change (on commit) is checked and saved.</summary>
    [ObservableProperty]
    public partial string PortText { get; set; } = string.Empty;

    /// <summary>The listener status from <see cref="IRemoteApiStatus"/> (<see cref="ControlSettingsEditing.DescribeApi"/>).</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsTokenRevealed { get; set; }

    [ObservableProperty]
    public partial string TokenText { get; set; } = string.Empty;

    /// <summary>The Show / Hide button label.</summary>
    public string RevealLabel => IsTokenRevealed ? "Hide" : "Show";

    /// <summary>The token text's accessible name: never the mask characters (<see cref="ControlSettingsEditing.TokenAccessibleName"/>).</summary>
    [ObservableProperty]
    public partial string TokenAccessibleName { get; set; } = "Access token";

    // ── Lifetime ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Ensures: reads the file again, fills the page, and follows store, status, port, and library events. Call on the UI thread.
    /// Ensures: writes nothing. A load that reads a different value raises <see cref="IControlSettingsStore.Changed"/>, so the host follows it.
    /// </summary>
    public async Task AttachAsync()
    {
        _dispatcher ??= DispatcherQueue.GetForCurrentThread();
        Subscribe();
        try
        {
            await _store.LoadAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("Control settings did not load ({ErrorType}).", ex.GetType().Name);
        }

        Rebuild();
    }

    /// <summary>Ensures: removes every handler, ends Learn, and hides the token again.</summary>
    public void Detach()
    {
        EndLearn(string.Empty);
        IsTokenRevealed = false;
        if (!_attached)
            return;

        _attached = false;
        _store.Changed -= OnStoreChanged;
        _apiStatus.Changed -= OnApiStatusChanged;
        _ports.DevicesChanged -= OnDevicesChanged;
        _macros.Changed -= OnLibraryChanged;
    }

    private void Subscribe()
    {
        if (_attached)
            return;

        _attached = true;
        _store.Changed += OnStoreChanged;
        _apiStatus.Changed += OnApiStatusChanged;
        _ports.DevicesChanged += OnDevicesChanged;
        _macros.Changed += OnLibraryChanged;
    }

    private void OnStoreChanged(object? sender, ControlSettings settings) =>
        OnUiThread(() =>
        {
            EndLearnIfBindingsChanged(_store.Current);
            if (ReferenceEquals(settings, _lastSaved))
                ApplyApi(_store.Current);
            else
                Rebuild();
        });

    private void OnApiStatusChanged(object? sender, RemoteApiStatusSnapshot status) => OnUiThread(() => ApplyApi(_store.Current));

    private void OnDevicesChanged(object? sender, EventArgs e) => OnUiThread(Rebuild);

    private void OnLibraryChanged(object? sender, MacroCatalog catalog) => OnUiThread(Rebuild);

    private void OnUiThread(Action action)
    {
        DispatcherQueue? queue = _dispatcher;
        if (!_attached || queue is null)
            return;

        if (queue.HasThreadAccess)
            action();
        else
            queue.TryEnqueue(() => { if (_attached) action(); });
    }

    // ── Rebuild ──────────────────────────────────────────────────────────────

    [RelayCommand]
    private void RefreshDevices() => Rebuild();

    /// <summary>
    /// Ensures: every field and row shows <see cref="IControlSettingsStore.Current"/>; saves nothing; a running Learn keeps its row. A failure
    /// (a device or library read) shows a message and never leaves the event that called it.
    /// </summary>
    private void Rebuild()
    {
        try
        {
            RebuildCore();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("The Control page did not refresh ({ErrorType}).", ex.GetType().Name);
            ErrorMessage = "The page did not refresh (" + ex.GetType().Name + "). Select Refresh to try again.";
        }
    }

    private void RebuildCore()
    {
        ControlSettings settings = _store.Current;
        IsReadFailed = _store.ReadFailed;
        IsEditable = !IsReadFailed;
        ApplyApi(settings);
        IsRebuilding = true;
        try
        {
            Bindings.Clear();
            IndexMaps.Clear();
            FillDevices(settings);
            FillChoices(settings);
            FillRows(settings);
        }
        finally
        {
            IsRebuilding = false;
        }
    }

    private void ApplyApi(ControlSettings settings)
    {
        _applying = true;
        try
        {
            ApiEnabled = settings.RemoteApi.Enabled;
            BindModeIndex = settings.RemoteApi.BindMode == ApiBindMode.Lan ? 1 : 0;
            PortText = settings.RemoteApi.HttpPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
            TokenText = ControlSettingsEditing.TokenText(settings.RemoteApi.RemoteApiToken, IsTokenRevealed);
            TokenAccessibleName = ControlSettingsEditing.TokenAccessibleName(settings.RemoteApi.RemoteApiToken, IsTokenRevealed);
            StatusText = ControlSettingsEditing.DescribeApi(settings.RemoteApi, _store.ReadFailed, _apiStatus.Current);
        }
        finally
        {
            _applying = false;
        }
    }

    // ── Remote API edits ─────────────────────────────────────────────────────

    partial void OnApiEnabledChanged(bool value)
    {
        if (!_applying)
            _ = SaveAsync(current => ControlSettingsEditing.SetApiEnabled(current, value), rebuild: false);
    }

    partial void OnBindModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsLan));
        if (!_applying && value is 0 or 1)
            _ = SaveAsync(current => ControlSettingsEditing.SetBindMode(current, value == 1 ? ApiBindMode.Lan : ApiBindMode.Localhost), rebuild: false);
    }

    partial void OnPortTextChanged(string value)
    {
        if (!_applying)
            _ = SaveAsync(current => ControlSettingsEditing.SetHttpPort(current, value), rebuild: false);
    }

    partial void OnIsTokenRevealedChanged(bool value)
    {
        OnPropertyChanged(nameof(RevealLabel));
        TokenText = ControlSettingsEditing.TokenText(_store.Current.RemoteApi.RemoteApiToken, value);
        TokenAccessibleName = ControlSettingsEditing.TokenAccessibleName(_store.Current.RemoteApi.RemoteApiToken, value);
    }

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    /// <summary>Ensures: shows or hides the token; creates it first when there is none. Writes nothing while read-failed.</summary>
    [RelayCommand]
    private async Task ToggleRevealAsync()
    {
        if (!IsTokenRevealed && await EnsureTokenAsync() is null)
            return;

        IsTokenRevealed = !IsTokenRevealed;
    }

    /// <summary>Ensures: the token to copy, created when there is none; null while read-failed or when it cannot be made.</summary>
    public async Task<string?> EnsureTokenAsync()
    {
        if (!IsEditable)
            return null;

        try
        {
            string token = await _store.GetOrCreateApiTokenAsync();
            ApplyApi(_store.Current);
            return token;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowFailure("The token could not be created", ex);
            return null;
        }
    }

    /// <summary>Ensures: a new token replaces the old one, which stops working at once. Call after the operator confirms.</summary>
    public async Task RegenerateTokenAsync()
    {
        if (!IsEditable)
            return;

        try
        {
            await _store.RegenerateApiTokenAsync();
            ErrorMessage = string.Empty;
            ApplyApi(_store.Current);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowFailure("The token could not be replaced", ex);
        }
    }

    // ── Save ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Ensures: one save at a time; <paramref name="edit"/> runs on the stored value inside the store's lock
    /// (<see cref="IControlSettingsStore.UpdateAsync"/>). A refused edit shows its message and writes nothing; a read-failed store is never
    /// written. With <paramref name="rebuild"/>, the rows show the saved value after. Never throws: the callers are UI events.
    /// </summary>
    private async Task SaveAsync(Func<ControlSettings, ControlSettingsEdit> edit, bool rebuild)
    {
        if (!IsEditable || _store.ReadFailed)
            return;

        await _saveGate.WaitAsync();
        try
        {
            await _store.UpdateAsync(current => _lastSaved = Accepted(edit(current)));
            ErrorMessage = string.Empty;
        }
        catch (EditRefusedException refused)
        {
            ErrorMessage = refused.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowFailure("The change was not saved", ex);
        }
        finally
        {
            _saveGate.Release();
        }

        ApplyApi(_store.Current);
        if (rebuild)
            Rebuild();
    }

    /// <summary>Ensures: the edited settings; a refused edit throws inside the store's lock, so the store writes nothing.</summary>
    private static ControlSettings Accepted(ControlSettingsEdit result) =>
        result.Settings ?? throw new EditRefusedException(result.Error ?? "The change was not saved.");

    /// <summary>An edit that <see cref="ControlSettingsEditing"/> refused. Only <see cref="SaveAsync"/> throws and catches it.</summary>
    private sealed class EditRefusedException(string message) : Exception(message);

    private void ShowFailure(string what, Exception ex)
    {
        // The exception type only: a message can quote file text, and the file holds the token.
        _logger.LogWarning("{What} ({ErrorType}).", what, ex.GetType().Name);
        ErrorMessage = what + " (" + ex.GetType().Name + ").";
        IsReadFailed = _store.ReadFailed;
        IsEditable = !IsReadFailed;
    }
}
