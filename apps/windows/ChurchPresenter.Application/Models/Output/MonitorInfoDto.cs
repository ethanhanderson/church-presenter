namespace ChurchPresenter.Models.Output;

/// <summary>Metadata for one display used when choosing output targets.</summary>
/// <param name="Index">Zero-based index in stable sort order.</param>
/// <param name="Name">Human-readable label.</param>
/// <param name="Width">Full display width in pixels.</param>
/// <param name="Height">Full display height in pixels.</param>
/// <param name="X">Full display origin X.</param>
/// <param name="Y">Full display origin Y.</param>
/// <param name="IsPrimary">Whether this is the primary display.</param>
/// <param name="RefreshRate">Optional refresh rate in Hz.</param>
/// <param name="DpiX">Horizontal dots per inch (default 96).</param>
/// <param name="DpiY">Vertical dots per inch (default 96).</param>
/// <param name="DeviceKey">Display-config monitor device path; empty when unknown (use <c>StableKey</c>).</param>
public sealed record MonitorInfoDto(
    int Index,
    string Name,
    int Width,
    int Height,
    int X,
    int Y,
    bool IsPrimary,
    uint? RefreshRate,
    float DpiX = 96f,
    float DpiY = 96f,
    string DeviceKey = "")
{
    /// <summary>Stable key of this physical monitor for bindings (I147); never the screen id (I20).</summary>
    /// <remarks>
    /// Ensures: equals <see cref="DeviceKey"/> when the host supplied one (the display-config monitor device path),
    /// otherwise <c>index:{Index}</c>; the same physical monitor keeps the same key across unplug and replug.
    /// </remarks>
    public string StableKey => string.IsNullOrEmpty(DeviceKey) ? $"index:{Index}" : DeviceKey;

    /// <summary>Monitor scale relative to 96 DPI.</summary>
    public float EffectiveDpiScale => DpiX > 0 ? DpiX / 96f : 1f;

    /// <summary>Longer physical edge in pixels.</summary>
    public int MaxEdge => Math.Max(Width, Height);
}