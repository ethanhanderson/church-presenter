using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Features.Cloud.Status;

/// <summary>What the status button and flyout show for one <see cref="SyncStatus"/>.</summary>
/// <param name="Glyph">Segoe Fluent icon glyph.</param>
/// <param name="Label">Short text beside the icon; empty shows the icon alone.</param>
/// <param name="Text">Full status line in the flyout.</param>
/// <param name="IsVisible">False hides the button (local only).</param>
/// <param name="IsSyncing">True shows the progress ring.</param>
/// <param name="IsPaused">True shows Resume and hides Pause.</param>
/// <param name="LastSyncAt">Time of the last good round, when the status carries it.</param>
internal sealed record SyncStatusPresentation(
    string Glyph,
    string Label,
    string Text,
    bool IsVisible,
    bool IsSyncing,
    bool IsPaused,
    DateTimeOffset? LastSyncAt)
{
    private const string Check = "";
    private const string Pause = "";
    private const string CloudOff = "";
    private const string Warning = "";
    private const string Person = "";

    /// <summary>Maps a status to its presentation. Pure.</summary>
    /// <remarks>Ensures: every <see cref="SyncStatus"/> case has one result; the local-only case is hidden.</remarks>
    public static SyncStatusPresentation For(SyncStatus status) => status switch
    {
        SyncStatus.LocalOnly => new("", "", "Not linked to a cloud workspace.", false, false, false, null),
        SyncStatus.SignedOut => new(Person, "Sign in", "Signed out. Edits stay on this PC until you sign in.", true, false, false, null),
        SyncStatus.Idle idle => new(Check, "", "Up to date.", true, false, false, idle.LastSyncAt),
        SyncStatus.Syncing s => Syncing(s),
        SyncStatus.Paused p => PausedView(p),
        SyncStatus.Offline o => new(CloudOff, "Offline", "Offline. Sync retries by itself.", true, false, false, o.LastSyncAt),
        SyncStatus.Failed f => new(Warning, "Sync problem", f.Message, true, false, false, null),
    };

    private static SyncStatusPresentation Syncing(SyncStatus.Syncing s)
    {
        var count = s.PendingUp + s.PendingDown;
        var label = count > 0 ? $"Syncing {count}" : "Syncing";
        var text = $"Syncing: {s.PendingUp} to upload, {s.PendingDown} to download.";
        return new SyncStatusPresentation("", label, text, true, true, false, null);
    }

    private static SyncStatusPresentation PausedView(SyncStatus.Paused p)
    {
        var until = p.Until.ToLocalTime().ToString("t");
        return new SyncStatusPresentation(Pause, "Until " + until, "Paused until " + until + ".", true, false, true, null);
    }
}
