namespace ChurchPresenter.Services.Media;

/// <summary>Machine-local audio output state used for advice and monitoring (MED-030, MED-053).</summary>
public sealed record AudioOutputRoutingSnapshot(bool MainOutputActive, bool NdiAudioEnabled, bool SdiAudioEnabled);

/// <summary>Duplicate-audio advice for output settings (MED-030, AC-006).</summary>
public static class DuplicateAudioAdvisor
{
    /// <summary>
    /// Ensures: true when the Main output is active and NDI or SDI audio is enabled; the host shows a dismissable warning recommending Main = None.
    /// Ensures: never changes routing and never mutes without operator consent.
    /// </summary>
    public static bool ShouldWarn(AudioOutputRoutingSnapshot snapshot) =>
        throw new NotImplementedException("Skeleton stub: duplicate audio warning (MED-030).");
}

/// <summary>
/// Output-audio monitoring tools on the routing settings surface (MED-053). Not registered in DI yet.
/// </summary>
public interface IOutputAudioMonitorService
{
    /// <summary>Ensures: plays a test tone on one internal channel of one device; stops on the next call or cancel.</summary>
    Task PlayTestToneAsync(string deviceId, int internalChannel, CancellationToken ct);

    /// <summary>Ensures: mute and solo are machine-local session state; they are never stored in presentation or support documents.</summary>
    void SetMute(int internalChannel, bool muted);

    /// <summary>Ensures: solo of one channel mutes the others until cleared; machine-local only.</summary>
    void SetSolo(int? internalChannel);
}

/// <summary>
/// Live video input discovery for USB, NDI, and SDI (MED-024, MED-028). Registered as ConfiguredVideoInputCatalog (USB and capture cards); NDI/SDI discovery is not built (C540).
/// </summary>
public interface ILiveVideoInputCatalog
{
    /// <summary>
    /// Ensures: returns configured inputs by logical <c>InputId</c> with current health; a missing device stays listed as Missing (MED-028).
    /// Ensures: device ids come from machine state, never from portable documents (I103).
    /// </summary>
    Task<IReadOnlyList<Backend.Media.LiveVideoInput>> GetInputsAsync(CancellationToken ct);
}
