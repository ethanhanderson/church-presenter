using ChurchPresenter.Backend.Media;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.Adapters.Media.Pipeline;

/// <summary>
/// Host discovery of USB, NDI, and SDI video inputs (MED-024, MED-028, MED-052). Not registered in DI yet.
/// Ensures: an unplugged device stays listed with Missing health and a placeholder frame; take never crashes.
/// Ensures: SDI audio is capped at 16 channels and NDI at 8 via <see cref="NetworkAudioChannelLimits.Clamp"/>; extra channels log a diagnostic.
/// Hardware tests for this adapter may be opt-in (M §6).
/// </summary>
internal sealed class NetworkVideoInputCatalog : ILiveVideoInputCatalog
{
    /// <inheritdoc />
    public Task<IReadOnlyList<LiveVideoInput>> GetInputsAsync(CancellationToken ct) =>
        throw new NotImplementedException("Skeleton stub: NDI/SDI live video input discovery (MED-024).");
}
