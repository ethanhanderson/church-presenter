using ChurchPresenter.Backend.Overlays;

namespace ChurchPresenter.Services.Output.Capture;

/// <summary>Capture codec (skeleton stub, REQ-OUT-075). No ProRes on Windows.</summary>
public enum CaptureCodec
{
    /// <summary>Opaque capture.</summary>
    H264,

    /// <summary>Capture with alpha.</summary>
    HapAlpha,
}

/// <summary>Encode profile. Size and frame rate may differ from the screen RenderSize.</summary>
/// <param name="Width">Encode width.</param>
/// <param name="Height">Encode height.</param>
/// <param name="FrameRate">Encode frame rate.</param>
/// <param name="Codec">Codec.</param>
public sealed record CaptureProfile(int Width, int Height, double FrameRate, CaptureCodec Codec);

/// <summary>
/// Start request for the one capture session (skeleton stub, REQ-OUT-071).
/// Requires: <see cref="Path"/> is set for <see cref="CaptureDestinationKind.File"/>; <see cref="RtmpUrl"/> is set for
/// <see cref="CaptureDestinationKind.Rtmp"/> (rtmp or rtmps scheme).
/// The stream key is a machine-local secret reference, never stored in a portable package.
/// </summary>
/// <param name="ScreenId">Source logical screen.</param>
/// <param name="Destination">Disk or RTMP.</param>
/// <param name="Profile">Encode profile.</param>
/// <param name="Path">Disk path.</param>
/// <param name="RtmpUrl">Ingest URL without the key.</param>
/// <param name="StreamKeySecretId">Id of the machine-local secret that holds the stream key.</param>
public sealed record CaptureRequest(
    string ScreenId,
    CaptureDestinationKind Destination,
    CaptureProfile Profile,
    string? Path = null,
    string? RtmpUrl = null,
    string? StreamKeySecretId = null);

/// <summary>Operator traffic-light capture health (REQ-OUT-073).</summary>
public enum CaptureHealthLevel
{
    /// <summary>Encoding and delivering.</summary>
    Green,

    /// <summary>Dropping frames or low bitrate.</summary>
    Yellow,

    /// <summary>Stopped by an error.</summary>
    Red,
}

/// <summary>Capture health report shown in the header and Diagnostics.</summary>
/// <param name="Level">Traffic-light level.</param>
/// <param name="Elapsed">Time since start.</param>
/// <param name="DroppedFrames">Dropped frame count.</param>
/// <param name="BitrateKbps">Measured bitrate.</param>
public sealed record CaptureHealthReport(CaptureHealthLevel Level, TimeSpan Elapsed, long DroppedFrames, double BitrateKbps);

/// <summary>Built-in encode presets 360p30 to 1080p60 (skeleton stub).</summary>
public static class CapturePresets
{
    /// <summary>Returns the built-in presets for a codec.</summary>
    /// <remarks>Ensures: ordered smallest to largest; every preset has an even width and height.</remarks>
    public static IReadOnlyList<CaptureProfile> For(CaptureCodec codec) =>
        throw new NotImplementedException("Skeleton stub: capture presets.");
}
