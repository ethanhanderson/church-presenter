using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// A GPU pixel shader the app can draw as a slide background or on a shader layer. Each is compiled HLSL in
/// Assets/Shaders, drawn live by Win2D at the screen's own resolution, so it never shows compression and costs no
/// disk space. ProPresenter has no generated backgrounds: every moving background there is a video file.
/// </summary>
public sealed record ShaderInfo(string Name, string File, string Note, Color A, Color B);

public static class ShaderCatalog
{
    static Color C(uint v) => Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);

    public static readonly List<ShaderInfo> All =
    [
        new("Aurora", "aurora.bin", "Slow curtains of light", C(0x2dd4bf), C(0x7c3aed)),
        new("Light rays", "rays.bin", "Soft rays from above", C(0xfbbf24), C(0x1e3a8a)),
        new("Bokeh", "bokeh.bin", "Drifting out-of-focus lights", C(0xf59e0b), C(0x3b82f6)),
        new("Waves", "waves.bin", "Calm lines along the lower third", C(0x22d3ee), C(0x4338ca)),
    ];

    public static ShaderInfo? Find(string name) => All.FirstOrDefault(s => s.Name == name);
}
