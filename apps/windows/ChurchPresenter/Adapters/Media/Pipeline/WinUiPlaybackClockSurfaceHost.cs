#nullable enable

using ChurchPresenter.Backend.Pipeline.HostAdapter;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.Media.Playback;

namespace ChurchPresenter.Adapters.Media.Pipeline;

/// <summary>
/// Hosts hidden <see cref="MediaPlayerElement"/> clock surfaces for audio-only (and announcement
/// media without video) players. Video uses frame-server <c>CopyFrameToVideoSurface</c> instead;
/// attaching both to one <see cref="MediaPlayer"/> is unsupported.
/// </summary>
public sealed class WinUiPlaybackClockSurfaceHost
{
    private readonly Grid _root;
    private readonly Dictionary<string, MediaPlayerElement> _elements = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the clock-surface host as an opacity-0 child of the canonical render anchor.</summary>
    public WinUiPlaybackClockSurfaceHost(Panel anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        _root = new Grid
        {
            Width = 2,
            Height = 2,
            Opacity = 0,
            IsHitTestVisible = false,
            IsTabStop = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        anchor.Children.Insert(0, _root);
    }

    /// <summary>
    /// Attaches <paramref name="player"/> to a 2×2 in-tree MediaPlayerElement so Windows pumps
    /// <see cref="MediaPlaybackSession.Position"/>. No-ops when the player is in frame-server mode.
    /// Ensures: audio-only and announcement players get a clock surface on the SAME player, so the lane position advances (REQ-WIN-010, AC-WIN-015).
    /// Ensures: never creates a second player (I100).
    /// </summary>
    public void Attach(LayerSlotId slotId, MediaPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.IsVideoFrameServerEnabled)
        {
            Detach(slotId);
            return;
        }

        MediaPlayerElement element = GetOrCreate(slotId);
        if (!ReferenceEquals(element.MediaPlayer, player))
            element.SetMediaPlayer(player);
    }

    /// <summary>Releases the clock surface for a destroyed slot. Does not dispose the player.</summary>
    public void Detach(LayerSlotId slotId)
    {
        string key = slotId.ToString();
        if (!_elements.Remove(key, out MediaPlayerElement? element))
            return;

        element.SetMediaPlayer(null);
        _root.Children.Remove(element);
    }

    /// <summary>Releases every clock surface (host shutdown).</summary>
    public void Clear()
    {
        foreach (MediaPlayerElement element in _elements.Values)
        {
            element.SetMediaPlayer(null);
            _root.Children.Remove(element);
        }

        _elements.Clear();
    }

    private MediaPlayerElement GetOrCreate(LayerSlotId slotId)
    {
        string key = slotId.ToString();
        if (_elements.TryGetValue(key, out MediaPlayerElement? existing))
            return existing;

        var element = new MediaPlayerElement
        {
            Width = 2,
            Height = 2,
            AreTransportControlsEnabled = false,
            AutoPlay = false,
            IsHitTestVisible = false,
            IsTabStop = false,
        };
        _root.Children.Add(element);
        _elements[key] = element;
        return element;
    }
}
