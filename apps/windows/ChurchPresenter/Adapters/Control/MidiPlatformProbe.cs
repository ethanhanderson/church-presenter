using System.Runtime.InteropServices;

using ChurchPresenter.Services.Automation;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Adapters.Control;

/// <summary>
/// Gathers <see cref="MidiPlatformFacts"/> for <see cref="MidiBackendSelector"/> (C819). Requires: called off the UI thread (the service check can take seconds).
/// Ensures: never throws; a failed check reads as unavailable, so the selector falls back to WinRT MIDI 1.0.
/// </summary>
internal static class MidiPlatformProbe
{
    /// <summary>Reads the build number, then runs the slow MIDI Services check only when it can change the choice.</summary>
    public static MidiPlatformFacts Gather(ILogger logger)
    {
        int build = OsBuild();
        bool present = MidiServicesBackend.IsBuilt;
        if (!MidiBackendSelector.ShouldProbeService(build, present))
            return new MidiPlatformFacts(build, present, false, false, false);

        try
        {
            (bool typesResolve, bool legacy, bool available) = MidiServicesBackend.ProbeRuntime(logger);
            return new MidiPlatformFacts(build, present, typesResolve, legacy, available);
        }
        catch (Exception)
        {
            // A missing runtime, a type load failure, or a stopped service: use WinRT MIDI 1.0.
            return new MidiPlatformFacts(build, present, false, false, false);
        }
    }

    /// <summary>The real Windows build number. <c>RtlGetVersion</c> is not subject to the manifest version lie.</summary>
    public static int OsBuild()
    {
        try
        {
            // RTL_OSVERSIONINFOW as raw bytes: no managed struct, so no field can go unread. Layout: five ULONGs, then WCHAR[128].
            byte[] info = new byte[OsVersionInfoSize];
            BitConverter.TryWriteBytes(info.AsSpan(0, sizeof(int)), OsVersionInfoSize);
            return RtlGetVersion(info) == 0 ? BitConverter.ToInt32(info, BuildNumberOffset) : Environment.OSVersion.Version.Build;
        }
        catch (Exception)
        {
            return Environment.OSVersion.Version.Build;
        }
    }

    private const int OsVersionInfoSize = (5 * sizeof(int)) + (128 * sizeof(char));
    private const int BuildNumberOffset = 3 * sizeof(int);

    // DllImport, not LibraryImport: the host does not allow unsafe blocks, which the LibraryImport generator needs for an array argument.
    [DllImport("ntdll.dll")]
    private static extern int RtlGetVersion([In, Out] byte[] versionInfo);
}