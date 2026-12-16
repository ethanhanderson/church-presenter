using System.Collections.ObjectModel;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.Features.Cloud.Status;

/// <summary>
/// State and commands of the sync status button and its flyout.
/// </summary>
/// <remarks>
/// Requires: <see cref="Refresh"/> runs on the UI thread. The engine raises <c>StatusChanged</c> on any thread, so the view marshals
/// <see cref="EngineChanged"/> and then calls <see cref="Refresh"/>.
/// Ensures: talks to the cloud layer only through <see cref="IWorkspaceSyncEngine"/> and <see cref="CloudBindingStore"/>; never touches the
/// live write path (I9, I11, I140); pausing never changes live output (I10).
/// </remarks>
public sealed partial class CloudStatusViewModel : ObservableObject, IDisposable
{
    private readonly IWorkspaceSyncEngine _engine;
    private readonly CloudBindingStore _bindings;
    private readonly IContentDirectoryService _content;
    private readonly TimeProvider _time;

    public CloudStatusViewModel(IWorkspaceSyncEngine engine, CloudBindingStore bindings, IContentDirectoryService content, TimeProvider time)
    {
        _engine = engine;
        _bindings = bindings;
        _content = content;
        _time = time;
        _engine.StatusChanged += OnEngineStatusChanged;
        Refresh();
    }

    /// <summary>Raised on any thread when the engine status changed. The view calls <see cref="Refresh"/> on the UI thread.</summary>
    public event EventHandler? EngineChanged;

    public ObservableCollection<ConflictRow> Conflicts { get; } = new();

    public ObservableCollection<string> UnableToSync { get; } = new();

    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    [ObservableProperty]
    public partial string Glyph { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Label { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LastSyncText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WorkspaceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSyncing { get; set; }

    [ObservableProperty]
    public partial bool IsPaused { get; set; }

    /// <summary>True when the status icon shows (the progress ring replaces it while syncing).</summary>
    [ObservableProperty]
    public partial bool ShowIcon { get; set; }

    /// <summary>True when the Pause menu shows.</summary>
    [ObservableProperty]
    public partial bool CanPause { get; set; }

    [ObservableProperty]
    public partial bool HasConflicts { get; set; }

    [ObservableProperty]
    public partial bool HasUnableToSync { get; set; }

    /// <summary>Reads the engine again. Requires: UI thread.</summary>
    public void Refresh()
    {
        var view = SyncStatusPresentation.For(_engine.Status);
        IsVisible = view.IsVisible;
        Glyph = view.Glyph;
        Label = view.Label;
        StatusText = view.Text;
        IsSyncing = view.IsSyncing;
        IsPaused = view.IsPaused;
        ShowIcon = !view.IsSyncing;
        CanPause = !view.IsPaused;
        LastSyncText = FormatLastSync(view.LastSyncAt);
        Replace(Conflicts, _engine.Conflicts.Select(ConflictRow.From));
        Replace(UnableToSync, _engine.UnableToSync.Select(p => p.Value ?? string.Empty));
        HasConflicts = Conflicts.Count > 0;
        HasUnableToSync = UnableToSync.Count > 0;
        _ = LoadWorkspaceNameAsync();
    }

    public void Dispose() => _engine.StatusChanged -= OnEngineStatusChanged;

    [RelayCommand]
    private Task SyncNowAsync() => _engine.SyncNowAsync();

    [RelayCommand]
    private Task PauseOneHourAsync() => PauseAsync(PauseDuration.OneHour);

    [RelayCommand]
    private Task PauseUntilEndOfDayAsync() => PauseAsync(PauseDuration.UntilEndOfDay);

    [RelayCommand]
    private Task PauseTwentyFourHoursAsync() => PauseAsync(PauseDuration.TwentyFourHours);

    [RelayCommand]
    private Task ResumeAsync() => _engine.ResumeAsync();

    [RelayCommand]
    private Task DismissConflictAsync(ConflictRow? row) =>
        row is null ? Task.CompletedTask : _engine.DismissConflictAsync(row.Item);

    private Task PauseAsync(PauseDuration duration) => _engine.PauseAsync(duration, _time.GetUtcNow());

    private void OnEngineStatusChanged(object? sender, EventArgs e) => EngineChanged?.Invoke(this, EventArgs.Empty);

    private static string FormatLastSync(DateTimeOffset? at) =>
        at is { } value ? "Last sync " + value.ToLocalTime().ToString("g") : "Not synced yet";

    private async Task LoadWorkspaceNameAsync()
    {
        try
        {
            var binding = await _bindings.GetAsync(_content.GetDocumentsDataDirectory()).ConfigureAwait(true);
            WorkspaceName = binding?.WorkspaceName ?? string.Empty;
        }
        catch (Exception)
        {
            WorkspaceName = string.Empty;
        }
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source)
            target.Add(item);
    }
}
