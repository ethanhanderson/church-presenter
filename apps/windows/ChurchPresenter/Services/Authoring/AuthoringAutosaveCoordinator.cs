using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Authoring;
using ChurchPresenter.Services.Settings;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Services.Authoring;

/// <summary>
/// Debounced autosave timer shared by Editor, Reflow, and Theme Library view models.
/// </summary>
public sealed class AuthoringAutosaveCoordinator : IDisposable
{
    private readonly ISettingsService _settings;
    private readonly Func<bool> _isDirty;
    private readonly Func<Task<bool>> _saveAsync;
    private readonly DispatcherQueue _dispatcher;
    private readonly ILogger _logger;
    private readonly bool _respectCreateGate;
    private CancellationTokenSource? _autoSaveCts;

    public AuthoringAutosaveCoordinator(
        ISettingsService settings,
        Func<bool> isDirty,
        Func<Task<bool>> saveAsync,
        DispatcherQueue dispatcher,
        ILogger logger,
        bool respectCreateGate = true)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _isDirty = isDirty ?? throw new ArgumentNullException(nameof(isDirty));
        _saveAsync = saveAsync ?? throw new ArgumentNullException(nameof(saveAsync));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _respectCreateGate = respectCreateGate;
    }

    public void Schedule(bool createdChange = false)
    {
        CancelTimer();

        EditorSettingsDto editorSettings = _settings.Settings.Editor;
        if (!AuthoringAutosavePolicy.ShouldSchedule(editorSettings, createdChange, _respectCreateGate))
            return;

        TimeSpan delay = AuthoringAutosavePolicy.GetDelay(editorSettings);
        _autoSaveCts = new CancellationTokenSource();
        CancellationToken token = _autoSaveCts.Token;
        _ = AutoSaveAfterDelayAsync(delay, token);
    }

    public void Cancel() => CancelTimer();

    public async Task<bool> FlushAsync()
    {
        CancelTimer();
        if (!_isDirty())
            return true;

        return await _saveAsync().ConfigureAwait(true);
    }

    public void Dispose() => CancelTimer();

    private void CancelTimer()
    {
        _autoSaveCts?.Cancel();
        _autoSaveCts = null;
    }

    private async Task AutoSaveAfterDelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_isDirty())
            return;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.TryEnqueue(async () =>
        {
            try
            {
                bool saved = await _saveAsync().ConfigureAwait(true);
                completion.TrySetResult(saved);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Authoring autosave failed.");
                completion.TrySetResult(false);
            }
        });

        await completion.Task.ConfigureAwait(false);
    }
}
