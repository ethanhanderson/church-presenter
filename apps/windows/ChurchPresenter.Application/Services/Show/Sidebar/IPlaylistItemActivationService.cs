using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// Takes a playlist row live on an explicit operator action (Enter, double click, deck card click).
/// Selection alone never calls this (invariant I1, LIB-058, LIB-067).
/// </summary>
public interface IPlaylistItemActivationService
{
    /// <summary>Activates one playlist row.</summary>
    /// <remarks>
    /// Requires: <paramref name="playlistId"/> and <paramref name="itemId"/> name an existing row; otherwise returns
    /// <see cref="SidebarCommandError.NotFound"/>.
    /// Ensures: a header dispatches its actions through <see cref="ICueDispatcher"/> (LIB-023).
    /// Ensures: a cue dispatches its ordered actions and holds no layer slot; zero actions is a valid no-op (LIB-009a).
    /// Ensures: a media row dispatches a media cue (LIB-010) to the stored destination layer of its Media Bin item, else the default layer (I153, C743).
    /// Ensures: a video stream goes to the Media layer and an audio stream to the Audio lane (LIB-009b).
    /// Ensures: an unreachable stream reports a diagnostic and changes no other layer (LIB-009b).
    /// Ensures: a presentation or placeholder row dispatches nothing.
    /// </remarks>
    Task<SidebarCommandResult> ActivateAsync(string playlistId, string itemId, CancellationToken cancellationToken);

    /// <summary>Takes one media row on a chosen layer and stores the choice on its Media Bin item (C743).</summary>
    /// <remarks>
    /// Requires: the row is a media row; else <see cref="SidebarCommandError.InvalidTarget"/>.
    /// Ensures (I153): a null or white-space <paramref name="destinationLayerId"/> takes on the default layer and clears the stored destination.
    /// A layer that is missing, off, or does not accept the media fails the take with the reason in <see cref="SidebarCommandResult.Message"/>;
    /// nothing moves to another layer and nothing is stored. A row whose file is not in the Media Bin takes once and stores nothing.
    /// </remarks>
    Task<SidebarCommandResult> ActivateOnLayerAsync(string playlistId, string itemId, string? destinationLayerId, CancellationToken cancellationToken);
}
