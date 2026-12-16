namespace ChurchPresenter.Backend.Media;

/// <summary>
/// How a live video input's linked audio follows the input (MED-026). Gap: C511 (not yet a field on <see cref="LiveVideoInput"/>).
/// </summary>
public enum LinkedAudioMode
{
    /// <summary>Linked audio never plays.</summary>
    Off,

    /// <summary>Linked audio plays while the input is live on the audience.</summary>
    On,

    /// <summary>Audio follows the input but starts muted.</summary>
    AutoOff,

    /// <summary>Audio follows the input and starts audible.</summary>
    AutoOn,
}

/// <summary>Linked-audio decision for one input take (MED-026, MED-027).</summary>
public static class LinkedAudioPolicy
{
    /// <summary>
    /// Ensures: false when <paramref name="mode"/> is Off; false for a stage-only take, even for AutoOn (AC-011, I §9).
    /// Ensures: true for On or AutoOn while the input is live on an audience screen; AutoOff starts muted (false).
    /// Ensures: never reads or changes Look routing (I101).
    /// </summary>
    public static bool ShouldPlayLinkedAudio(LinkedAudioMode mode, bool isAudienceTake, bool inputIsLive) =>
        throw new NotImplementedException("Skeleton stub: linked audio policy (MED-026).");
}

/// <summary>Per-transport channel caps for network and SDI audio (MED-052).</summary>
public static class NetworkAudioChannelLimits
{
    public const int MaxSdiChannels = 16;
    public const int MaxNdiChannels = 8;

    /// <summary>
    /// Ensures: returns min(<paramref name="requestedChannels"/>, cap for <paramref name="transport"/>);
    /// sets <paramref name="exceeded"/> when channels were dropped so the caller logs a diagnostic; never throws for a large value.
    /// </summary>
    public static int Clamp(LiveVideoTransportKind transport, int requestedChannels, out bool exceeded) =>
        throw new NotImplementedException("Skeleton stub: NDI/SDI audio channel caps (MED-052).");
}
