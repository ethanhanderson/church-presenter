using System.Numerics;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// Draws one GPU pixel shader from ShaderCatalog, live, every frame. All views share one clock, so the preview,
/// a thumbnail and the output show the same frame of the same background.
/// </summary>
public sealed class ShaderView : UserControl
{
    static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    static readonly Dictionary<string, byte[]> Code = [];

    readonly CanvasControl _canvas = new();
    PixelShaderEffect? _effect;
    string _loaded = "";
    bool _ticking;

    public ShaderView()
    {
        Content = _canvas;
        IsHitTestVisible = false;
        _canvas.Draw += OnDraw;
        _canvas.CreateResources += (_, _) => { _effect = null; _loaded = ""; };
        Loaded += (_, _) => { if (!_ticking) { CompositionTarget.Rendering += OnFrame; _ticking = true; } };
        // A view moved between parents unloads and loads again, in either order: stop only if it stays unloaded.
        Unloaded += (_, _) => DispatcherQueue.TryEnqueue(() => { if (!IsLoaded && _ticking) { CompositionTarget.Rendering -= OnFrame; _ticking = false; } });
    }

    public string Shader { get; set; } = "";
    public Color? A { get; set; }
    public Color? B { get; set; }
    public double Intensity { get; set; } = 0.6;

    void OnFrame(object? sender, object e) => _canvas.Invalidate();

    static byte[]? Load(string file)
    {
        if (Code.TryGetValue(file, out var b)) return b;
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Shaders", file);
        if (!File.Exists(path)) return null;
        return Code[file] = File.ReadAllBytes(path);
    }

    static Vector4 V(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, 1);

    void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (ShaderCatalog.Find(Shader) is not { } info) return;
        if (_effect is null || _loaded != info.File)
        {
            if (Load(info.File) is not { } bytes) return;
            _effect = new PixelShaderEffect(bytes);
            _loaded = info.File;
        }
        // The shader works in pixels: its scene position counts device pixels, so its size must too.
        float scale = sender.Dpi / 96f;
        var w = (float)sender.Size.Width; var h = (float)sender.Size.Height;
        _effect.Properties["time"] = (float)Clock.Elapsed.TotalSeconds;
        _effect.Properties["size"] = new Vector2(w * scale, h * scale);
        _effect.Properties["colorA"] = V(A ?? info.A);
        _effect.Properties["colorB"] = V(B ?? info.B);
        _effect.Properties["intensity"] = (float)Intensity;
        args.DrawingSession.DrawImage(_effect, new Windows.Foundation.Rect(0, 0, w, h), new Windows.Foundation.Rect(0, 0, w, h));
    }
}
