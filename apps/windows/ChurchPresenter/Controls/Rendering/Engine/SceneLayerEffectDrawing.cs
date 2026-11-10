#nullable enable

using System.Numerics;

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Paints the object effect stack: backdrop, drop shadows, inner shadows, then blur, noise, and texture (REQ-OBJ-014).
/// </summary>
internal static class SceneLayerEffectDrawing
{
    [ThreadStatic]
    private static ICanvasImage? _backdrop;

    /// <summary>Backdrop image for the node currently being drawn.</summary>
    internal static ICanvasImage? Backdrop => _backdrop;

    internal static IDisposable UseBackdrop(ICanvasImage? image)
    {
        ICanvasImage? previous = _backdrop;
        _backdrop = image;
        return new BackdropRestore(previous);
    }

    public static void Draw(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SlideSceneNode node,
        ICanvasImage? backdrop,
        Action<CanvasDrawingSession> drawFills,
        Action<CanvasDrawingSession> drawStrokes)
    {
        IReadOnlyList<SceneLayerEffect> effects = node.Effects;
        if (effects.Count == 0)
        {
            drawFills(session);
            drawStrokes(session);
            return;
        }

        CanvasDevice device = session.Device;
        if (!NeedsCompositedEffects(effects))
        {
            DrawDropShadows(session, device, geometry, effects, shadowSource: null);
            SceneFeatherEffects.DrawWithFeather(
                session,
                geometry,
                node.Feather,
                inner =>
                {
                    drawFills(inner);
                    DrawInnerShadows(inner, device, geometry, effects);
                    drawStrokes(inner);
                });
            return;
        }

        Matrix3x2 nodeTransform = session.Transform;
        DrawBackdrop(session, geometry, nodeTransform, backdrop, effects);

        using CanvasCommandList objects = new(device);
        using (CanvasDrawingSession objectSession = objects.CreateDrawingSession())
        {
            objectSession.Clear(Color.FromArgb(0, 0, 0, 0));
            ReserveOutset(objectSession, bounds, OverflowPad(effects));
            SceneFeatherEffects.DrawWithFeather(
                objectSession,
                geometry,
                node.Feather,
                inner =>
                {
                    drawFills(inner);
                    DrawInnerShadows(inner, device, geometry, effects);
                    drawStrokes(inner);
                });
        }

        ICanvasImage composited = objects;
        using CanvasCommandList? shadowed = HasEnabledKind(effects, SceneEffectKind.DropShadow)
            ? new CanvasCommandList(device)
            : null;
        if (shadowed != null)
        {
            using CanvasDrawingSession shadowSession = shadowed.CreateDrawingSession();
            shadowSession.Clear(Color.FromArgb(0, 0, 0, 0));
            ReserveOutset(shadowSession, bounds, OverflowPad(effects));
            DrawDropShadows(shadowSession, device, geometry, effects, shadowSource: null);
            shadowSession.DrawImage(objects);
            composited = shadowed;
        }

        var held = new List<IDisposable>();
        try
        {
            ICanvasImage current = ApplyPostEffects(device, composited, bounds, effects, held);
            session.DrawImage(current);
        }
        finally
        {
            foreach (IDisposable item in held)
                item.Dispose();
        }
    }

    /// <summary>
    /// Drop and inner shadows draw directly. Blur, noise, texture, and backdrop effects need an image.
    /// </summary>
    private static bool NeedsCompositedEffects(IReadOnlyList<SceneLayerEffect> effects)
    {
        foreach (SceneLayerEffect effect in effects)
        {
            if (!effect.Enabled)
                continue;

            if (effect.Kind is not (SceneEffectKind.DropShadow or SceneEffectKind.InnerShadow))
                return true;
        }

        return false;
    }

    private static bool HasEnabledKind(IReadOnlyList<SceneLayerEffect> effects, SceneEffectKind kind)
    {
        foreach (SceneLayerEffect effect in effects)
        {
            if (effect.Enabled && effect.Kind == kind)
                return true;
        }

        return false;
    }

    /// <summary>Paints effects for an already-rendered image, such as a group's children.</summary>
    public static void DrawImage(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SlideSceneNode node,
        ICanvasImage? backdrop,
        ICanvasImage source)
    {
        if (node.Effects.Count == 0)
        {
            session.DrawImage(source);
            return;
        }

        Draw(
            session,
            geometry,
            bounds,
            node,
            backdrop,
            drawFills: target => target.DrawImage(source),
            drawStrokes: static _ => { });
    }

    private static void DrawBackdrop(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Matrix3x2 nodeTransform,
        ICanvasImage? backdrop,
        IReadOnlyList<SceneLayerEffect> effects)
    {
        if (backdrop == null)
            return;

        SceneLayerEffect? effect = null;
        foreach (SceneLayerEffect candidate in effects)
        {
            if (!candidate.Enabled)
                continue;
            if (candidate.Kind is SceneEffectKind.BackgroundBlur or SceneEffectKind.Glass)
            {
                effect = candidate;
                break;
            }
        }

        if (effect == null)
            return;

        session.Transform = Matrix3x2.Identity;
        try
        {
            using CanvasGeometry world = geometry.Transform(nodeTransform);
            Rect worldBounds = world.ComputeBounds();
            if (effect.Kind == SceneEffectKind.Glass)
                DrawGlass(session, world, worldBounds, backdrop, effect);
            else
                DrawBackgroundBlur(session, world, worldBounds, backdrop, effect);
        }
        finally
        {
            session.Transform = nodeTransform;
        }
    }

    private static void DrawBackgroundBlur(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        ICanvasImage backdrop,
        SceneLayerEffect effect)
    {
        var held = new List<IDisposable>();
        try
        {
            ICanvasImage blurred = BlurImage(session.Device, backdrop, bounds, effect, held);
            using CanvasActiveLayer clip = session.CreateLayer(1f, geometry);
            session.DrawImage(blurred);
        }
        finally
        {
            foreach (IDisposable item in held)
                item.Dispose();
        }
    }

    private static void DrawGlass(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        ICanvasImage backdrop,
        SceneLayerEffect effect)
    {
        float frost = (float)(Math.Clamp(effect.Frost, 0, 100) * 0.45);
        using GaussianBlurEffect blurred = new()
        {
            Source = backdrop,
            BlurAmount = Math.Max(frost, 0.5f),
            BorderMode = EffectBorderMode.Soft,
            Optimization = EffectOptimization.Speed,
        };

        double radians = effect.LightAngle * Math.PI / 180d;
        float refract = (float)(effect.Refraction / 100d * 28d);
        using Transform2DEffect shifted = new()
        {
            Source = blurred,
            TransformMatrix = Matrix3x2.CreateTranslation(
                (float)(Math.Cos(radians) * refract),
                (float)(Math.Sin(radians) * refract)),
        };

        using (CanvasActiveLayer clip = session.CreateLayer(1f, geometry))
            session.DrawImage(shifted);

        if (effect.Dispersion > 0.5)
        {
            float fringe = (float)(effect.Dispersion / 100d * 10d);
            using Transform2DEffect warm = new()
            {
                Source = shifted,
                TransformMatrix = Matrix3x2.CreateTranslation(fringe, 0),
            };
            using Transform2DEffect cool = new()
            {
                Source = shifted,
                TransformMatrix = Matrix3x2.CreateTranslation(-fringe, fringe * 0.35f),
            };
            using (CanvasActiveLayer warmLayer = session.CreateLayer(0.28f, geometry))
                session.DrawImage(warm);
            using (CanvasActiveLayer coolLayer = session.CreateLayer(0.22f, geometry))
                session.DrawImage(cool);
        }

        DrawGlassHighlight(session, geometry, bounds, effect);
    }

    private static void DrawGlassHighlight(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SceneLayerEffect effect)
    {
        double radians = effect.LightAngle * Math.PI / 180d;
        var center = new Vector2((float)(bounds.X + bounds.Width / 2), (float)(bounds.Y + bounds.Height / 2));
        float reach = (float)(Math.Max(bounds.Width, bounds.Height) * 0.75);
        var start = new Vector2(
            center.X - (float)(Math.Cos(radians) * reach),
            center.Y - (float)(Math.Sin(radians) * reach));
        var end = new Vector2(
            center.X + (float)(Math.Cos(radians) * reach),
            center.Y + (float)(Math.Sin(radians) * reach));
        float intensity = (float)Math.Clamp(effect.LightIntensity, 0, 1);
        float rim = (float)(4 + (effect.Depth / 100d * Math.Min(bounds.Width, bounds.Height) * 0.35) + (effect.Splay / 100d * 28d));

        using CanvasLinearGradientBrush brush = new(
            session,
            [
                new CanvasGradientStop { Position = 0, Color = Color.FromArgb(0, 255, 255, 255) },
                new CanvasGradientStop { Position = 0.45f, Color = Color.FromArgb((byte)(180 * intensity), 255, 255, 255) },
                new CanvasGradientStop { Position = 1, Color = Color.FromArgb(0, 255, 255, 255) },
            ])
        {
            StartPoint = start,
            EndPoint = end,
        };

        using CanvasActiveLayer clip = session.CreateLayer(intensity, geometry);
        session.DrawGeometry(geometry, brush, Math.Max(1f, rim));
    }

    private static void DrawInnerShadows(
        CanvasDrawingSession session,
        CanvasDevice device,
        CanvasGeometry geometry,
        IReadOnlyList<SceneLayerEffect> effects)
    {
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            SceneLayerEffect effect = effects[i];
            if (!effect.Enabled || effect.Kind != SceneEffectKind.InnerShadow)
                continue;

            DrawInnerShadow(session, device, geometry, effect);
        }
    }

    private static void DrawInnerShadow(
        CanvasDrawingSession session,
        CanvasDevice device,
        CanvasGeometry geometry,
        SceneLayerEffect effect)
    {
        Color tint = OpaqueTint(effect.Color);
        using CanvasCommandList mask = new(device);
        using (CanvasDrawingSession maskSession = mask.CreateDrawingSession())
        {
            maskSession.Clear(Color.FromArgb(0, 0, 0, 0));
            ReserveShadowOutset(maskSession, geometry, effect);
            maskSession.FillGeometry(geometry, tint);
        }

        ICanvasImage shaped = mask;
        using MorphologyEffect? spread = CreateSpread(mask, effect.Spread, inner: true);
        if (spread != null)
            shaped = spread;

        using GaussianBlurEffect? blur = effect.Blur > 0.01
            ? new GaussianBlurEffect
            {
                Source = shaped,
                BlurAmount = (float)effect.Blur,
                BorderMode = EffectBorderMode.Soft,
                Optimization = EffectOptimization.Speed,
            }
            : null;

        using CanvasActiveLayer clip = session.CreateLayer((float)Math.Clamp(effect.Opacity, 0, 1), geometry);
        session.DrawImage(blur ?? shaped, (float)effect.OffsetX, (float)effect.OffsetY);
    }

    private static void DrawDropShadows(
        CanvasDrawingSession session,
        CanvasDevice device,
        CanvasGeometry geometry,
        IReadOnlyList<SceneLayerEffect> effects,
        ICanvasImage? shadowSource)
    {
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            SceneLayerEffect effect = effects[i];
            if (!effect.Enabled || effect.Kind != SceneEffectKind.DropShadow)
                continue;

            if (effect.Blur <= 0 && Math.Abs(effect.OffsetX) <= double.Epsilon && Math.Abs(effect.OffsetY) <= double.Epsilon && Math.Abs(effect.Spread) <= double.Epsilon)
                continue;

            DrawDropShadow(session, device, geometry, effect, shadowSource);
        }
    }

    private static void DrawDropShadow(
        CanvasDrawingSession session,
        CanvasDevice device,
        CanvasGeometry geometry,
        SceneLayerEffect effect,
        ICanvasImage? shadowSource)
    {
        Color tint = OpaqueTint(effect.Color);
        using CanvasCommandList mask = new(device);
        ICanvasImage shaped;
        using ColorMatrixEffect? recolor = shadowSource == null
            ? null
            : new ColorMatrixEffect
        {
            Source = shadowSource,
            ColorMatrix = new Matrix5x4(
                0, 0, 0, 0,
                0, 0, 0, 0,
                0, 0, 0, 0,
                0, 0, 0, 1,
                tint.R / 255f, tint.G / 255f, tint.B / 255f, 0),
        };
        if (recolor != null)
            shaped = recolor;
        else
        {
            using (CanvasDrawingSession maskSession = mask.CreateDrawingSession())
            {
                maskSession.Clear(Color.FromArgb(0, 0, 0, 0));
                ReserveShadowOutset(maskSession, geometry, effect);
                maskSession.FillGeometry(geometry, tint);
            }

            shaped = mask;
        }

        using MorphologyEffect? spread = CreateSpread(shaped, effect.Spread, inner: false);
        if (spread != null)
            shaped = spread;

        using GaussianBlurEffect? blur = effect.Blur > 0.01
            ? new GaussianBlurEffect
            {
                Source = shaped,
                BlurAmount = (float)effect.Blur,
                BorderMode = EffectBorderMode.Soft,
                Optimization = EffectOptimization.Speed,
            }
            : null;

        using CanvasActiveLayer layer = session.CreateLayer((float)Math.Clamp(effect.Opacity, 0, 1));
        session.DrawImage(blur ?? shaped, (float)effect.OffsetX, (float)effect.OffsetY);
    }

    private static ICanvasImage ApplyPostEffects(
        CanvasDevice device,
        ICanvasImage source,
        Rect bounds,
        IReadOnlyList<SceneLayerEffect> effects,
        List<IDisposable> held)
    {
        ICanvasImage current = source;
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            SceneLayerEffect effect = effects[i];
            if (!effect.Enabled)
                continue;

            ICanvasImage? next = effect.Kind switch
            {
                SceneEffectKind.LayerBlur => BlurImage(device, current, bounds, effect, held),
                SceneEffectKind.Noise => ApplyNoise(current, bounds, effect, held),
                SceneEffectKind.Texture => ApplyTexture(device, current, bounds, effect, held),
                _ => null,
            };
            if (next != null)
                current = next;
        }

        return current;
    }

    private static ICanvasImage BlurImage(
        CanvasDevice device,
        ICanvasImage source,
        Rect bounds,
        SceneLayerEffect effect,
        List<IDisposable> held)
    {
        bool progressive = effect.BlurStyle == SceneBlurStyle.Progressive;
        float amount = (float)Math.Max(0, progressive ? effect.EndBlur : effect.Blur);
        if (!progressive)
        {
            if (amount <= 0.01f)
                return source;

            var blur = new GaussianBlurEffect
            {
                Source = source,
                BlurAmount = amount,
                BorderMode = EffectBorderMode.Soft,
                Optimization = EffectOptimization.Speed,
            };
            held.Add(blur);
            return blur;
        }

        float start = (float)Math.Max(0, effect.StartBlur);
        float end = (float)Math.Max(0, effect.EndBlur);
        var hard = new GaussianBlurEffect
        {
            Source = source,
            BlurAmount = Math.Max(start, 0.01f),
            BorderMode = EffectBorderMode.Soft,
            Optimization = EffectOptimization.Speed,
        };
        var soft = new GaussianBlurEffect
        {
            Source = source,
            BlurAmount = Math.Max(end, 0.01f),
            BorderMode = EffectBorderMode.Soft,
            Optimization = EffectOptimization.Speed,
        };
        var gradientMask = new CanvasCommandList(device);
        using (CanvasDrawingSession maskSession = gradientMask.CreateDrawingSession())
        {
            var inflated = new Rect(
                bounds.X - 64,
                bounds.Y - 64,
                Math.Max(1, bounds.Width) + 128,
                Math.Max(1, bounds.Height) + 128);
            using CanvasLinearGradientBrush brush = new(
                maskSession,
                [
                    new CanvasGradientStop { Position = 0, Color = Color.FromArgb(0, 255, 255, 255) },
                    new CanvasGradientStop { Position = 1, Color = Color.FromArgb(255, 255, 255, 255) },
                ])
            {
                StartPoint = new Vector2((float)inflated.X, (float)inflated.Y),
                EndPoint = new Vector2((float)inflated.X, (float)(inflated.Y + inflated.Height)),
            };
            maskSession.FillRectangle(inflated, brush);
        }

        var maskedEnd = new AlphaMaskEffect { Source = soft, AlphaMask = gradientMask };
        var composite = new CompositeEffect
        {
            Mode = CanvasComposite.SourceOver,
            Sources = { hard, maskedEnd },
        };
        held.Add(hard);
        held.Add(soft);
        held.Add(gradientMask);
        held.Add(maskedEnd);
        held.Add(composite);
        return composite;
    }

    private static ICanvasImage? ApplyNoise(
        ICanvasImage source,
        Rect bounds,
        SceneLayerEffect effect,
        List<IDisposable> held)
    {
        if (effect.Density <= 0.001 || effect.Opacity <= 0.001 && effect.NoiseStyle == SceneNoiseStyle.Multi)
            return null;

        var noise = new TurbulenceEffect
        {
            Noise = TurbulenceEffectNoise.FractalSum,
            Octaves = 2,
            Frequency = new Vector2(
                (float)(0.85 / effect.SizeX),
                (float)(0.85 / effect.SizeY)),
            Size = new Vector2((float)Math.Max(1, bounds.Width), (float)Math.Max(1, bounds.Height)),
            Seed = 3,
        };
        var placed = new Transform2DEffect
        {
            Source = noise,
            TransformMatrix = Matrix3x2.CreateTranslation((float)bounds.X, (float)bounds.Y),
        };
        held.Add(noise);
        held.Add(placed);

        ICanvasImage grain = placed;
        if (effect.NoiseStyle == SceneNoiseStyle.Mono)
            grain = TintNoise(placed, effect.Color, effect.Opacity, invert: false, held);
        else if (effect.NoiseStyle == SceneNoiseStyle.Duo)
            grain = DuoNoise(placed, effect, held);
        else
        {
            var faded = new OpacityEffect { Source = placed, Opacity = (float)Math.Clamp(effect.Opacity, 0, 1) };
            held.Add(faded);
            grain = faded;
        }

        var density = new OpacityEffect { Source = grain, Opacity = (float)Math.Clamp(effect.Density, 0, 1) };
        var onLayer = new AlphaMaskEffect { Source = density, AlphaMask = source };
        var composite = new CompositeEffect
        {
            Mode = CanvasComposite.SourceOver,
            Sources = { source, onLayer },
        };
        held.Add(density);
        held.Add(onLayer);
        held.Add(composite);
        return composite;
    }

    private static ICanvasImage TintNoise(
        ICanvasImage noise,
        string color,
        double opacity,
        bool invert,
        List<IDisposable> held)
    {
        Color tint = OpaqueTint(color);
        float alpha = (float)Math.Clamp(opacity, 0, 1);
        // Turbulence keeps alpha opaque and stores the grain in RGB. The 4th
        // matrix column is the output alpha, so the luminance has to land there.
        // A flat RGB tint with alpha 0 is invisible.
        float grain = alpha / 3f;
        float signed = invert ? -grain : grain;
        float alphaOffset = invert ? alpha : 0f;
        var matrix = new ColorMatrixEffect
        {
            Source = noise,
            ClampOutput = true,
            ColorMatrix = new Matrix5x4(
                0, 0, 0, signed,
                0, 0, 0, signed,
                0, 0, 0, signed,
                0, 0, 0, 0,
                tint.R / 255f, tint.G / 255f, tint.B / 255f, alphaOffset),
        };
        held.Add(matrix);
        return matrix;
    }

    private static ICanvasImage DuoNoise(ICanvasImage noise, SceneLayerEffect effect, List<IDisposable> held)
    {
        ICanvasImage secondary = TintNoise(noise, effect.SecondaryColor, effect.SecondaryOpacity, invert: true, held);
        ICanvasImage primary = TintNoise(noise, effect.Color, effect.Opacity, invert: false, held);
        var composite = new CompositeEffect
        {
            Mode = CanvasComposite.SourceOver,
            Sources = { secondary, primary },
        };
        held.Add(composite);
        return composite;
    }

    private static ICanvasImage? ApplyTexture(
        CanvasDevice device,
        ICanvasImage source,
        Rect bounds,
        SceneLayerEffect effect,
        List<IDisposable> held)
    {
        int radius = (int)Math.Clamp(Math.Ceiling(effect.Radius), 0, 128);
        if (radius < 1)
            return null;

        var eroded = new MorphologyEffect
        {
            Source = source,
            Mode = MorphologyEffectMode.Erode,
            Width = radius,
            Height = radius,
        };
        var edge = new ArithmeticCompositeEffect
        {
            Source1 = source,
            Source2 = eroded,
            MultiplyAmount = 0,
            Source1Amount = 1,
            Source2Amount = -1,
            Offset = 0,
        };
        var noise = new TurbulenceEffect
        {
            Noise = TurbulenceEffectNoise.Turbulence,
            Octaves = 1,
            Frequency = new Vector2((float)(1.1 / effect.SizeX), (float)(1.1 / effect.SizeY)),
            Size = new Vector2((float)Math.Max(1, bounds.Width + radius * 2), (float)Math.Max(1, bounds.Height + radius * 2)),
            Seed = 7,
        };
        var placed = new Transform2DEffect
        {
            Source = noise,
            TransformMatrix = Matrix3x2.CreateTranslation((float)(bounds.X - radius), (float)(bounds.Y - radius)),
        };
        var edgeNoise = new AlphaMaskEffect { Source = placed, AlphaMask = edge };
        var punched = new CompositeEffect
        {
            Mode = CanvasComposite.DestinationOut,
            Sources = { source, edgeNoise },
        };
        held.Add(eroded);
        held.Add(edge);
        held.Add(noise);
        held.Add(placed);
        held.Add(edgeNoise);
        held.Add(punched);

        if (effect.ClipToShape)
            return punched;

        var dilated = new MorphologyEffect
        {
            Source = source,
            Mode = MorphologyEffectMode.Dilate,
            Width = radius,
            Height = radius,
        };
        var outside = new ArithmeticCompositeEffect
        {
            Source1 = dilated,
            Source2 = source,
            MultiplyAmount = 0,
            Source1Amount = 1,
            Source2Amount = -1,
            Offset = 0,
        };
        var outsideNoise = new AlphaMaskEffect { Source = placed, AlphaMask = outside };
        var extended = new CompositeEffect
        {
            Mode = CanvasComposite.SourceOver,
            Sources = { punched, outsideNoise },
        };
        held.Add(dilated);
        held.Add(outside);
        held.Add(outsideNoise);
        held.Add(extended);
        return extended;
    }

    private static float OverflowPad(IReadOnlyList<SceneLayerEffect> effects)
    {
        float pad = 8f;
        foreach (SceneLayerEffect effect in effects)
        {
            if (!effect.Enabled)
                continue;

            float next = effect.Kind switch
            {
                SceneEffectKind.DropShadow => (float)(effect.Blur + Math.Abs(effect.Spread) + Math.Abs(effect.OffsetX) + Math.Abs(effect.OffsetY)),
                SceneEffectKind.LayerBlur => (float)Math.Max(effect.Blur, Math.Max(effect.StartBlur, effect.EndBlur)),
                SceneEffectKind.Texture when !effect.ClipToShape => (float)Math.Abs(effect.Radius),
                SceneEffectKind.Noise => 4f,
                _ => 0f,
            };
            pad = Math.Max(pad, next + 4f);
        }

        return pad;
    }

    private static void ReserveOutset(CanvasDrawingSession session, Rect bounds, float pad)
    {
        if (pad <= 0)
            return;

        session.FillRectangle(
            new Rect(bounds.X - pad, bounds.Y - pad, Math.Max(1, bounds.Width) + (pad * 2), Math.Max(1, bounds.Height) + (pad * 2)),
            Color.FromArgb(0, 0, 0, 0));
    }

    private static void ReserveShadowOutset(CanvasDrawingSession session, CanvasGeometry geometry, SceneLayerEffect effect)
    {
        Rect bounds = geometry.ComputeBounds();
        float pad = (float)(effect.Blur + Math.Abs(effect.Spread) + Math.Abs(effect.OffsetX) + Math.Abs(effect.OffsetY)) + 4f;
        ReserveOutset(session, bounds, pad);
    }

    private static MorphologyEffect? CreateSpread(ICanvasImage source, double spread, bool inner)
    {
        if (Math.Abs(spread) < 0.5)
            return null;

        bool dilate = inner ? spread < 0 : spread > 0;
        int amount = (int)Math.Clamp(Math.Ceiling(Math.Abs(spread)), 1, 128);
        return new MorphologyEffect
        {
            Source = source,
            Mode = dilate ? MorphologyEffectMode.Dilate : MorphologyEffectMode.Erode,
            Width = amount,
            Height = amount,
        };
    }

    private static Color OpaqueTint(string? color)
    {
        Color parsed = SceneColor.Parse(color, SceneColor.Black);
        return Color.FromArgb(255, parsed.R, parsed.G, parsed.B);
    }

    private static Color WithOpacity(Color color, double opacity)
    {
        byte alpha = (byte)Math.Clamp(opacity * 255d, 0, 255);
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    private sealed class BackdropRestore(ICanvasImage? previous) : IDisposable
    {
        public void Dispose() => _backdrop = previous;
    }
}
