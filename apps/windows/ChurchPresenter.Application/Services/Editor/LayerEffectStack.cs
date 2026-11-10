using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Effect-stack caps, defaults, and legacy drop-shadow projection (REQ-OBJ-014).
/// </summary>
public static class LayerEffectStack
{
    public const string DropShadow = "drop-shadow";
    public const string InnerShadow = "inner-shadow";
    public const string LayerBlur = "layer-blur";
    public const string BackgroundBlur = "background-blur";
    public const string Noise = "noise";
    public const string Texture = "texture";
    public const string Glass = "glass";

    public static readonly string[] Kinds =
    [
        InnerShadow,
        DropShadow,
        LayerBlur,
        BackgroundBlur,
        Noise,
        Texture,
        Glass,
    ];

    public static string KindOf(LayerEffectModel effect) => effect switch
    {
        DropShadowEffectModel => DropShadow,
        InnerShadowEffectModel => InnerShadow,
        LayerBlurEffectModel => LayerBlur,
        BackgroundBlurEffectModel => BackgroundBlur,
        NoiseEffectModel => Noise,
        TextureEffectModel => Texture,
        GlassEffectModel => Glass,
        _ => string.Empty,
    };

    public static string DisplayName(string kind) => kind switch
    {
        InnerShadow => "Inner shadow",
        DropShadow => "Drop shadow",
        LayerBlur => "Layer blur",
        BackgroundBlur => "Background blur",
        Noise => "Noise",
        Texture => "Texture",
        Glass => "Glass",
        _ => "Effect",
    };

    public static bool IsDropShadow(LayerEffectModel effect) => effect is DropShadowEffectModel;

    public static bool CanAdd(IReadOnlyList<LayerEffectModel> effects, string kind) =>
        Count(effects, kind) < Cap(kind);

    public static bool CanChangeKind(IReadOnlyList<LayerEffectModel> effects, int index, string kind)
    {
        if (index < 0 || index >= effects.Count)
            return false;

        if (string.Equals(KindOf(effects[index]), kind, StringComparison.Ordinal))
            return true;

        int count = Count(effects, kind);
        if (string.Equals(KindOf(effects[index]), kind, StringComparison.Ordinal))
            count--;

        return count < Cap(kind);
    }

    public static LayerEffectModel CreateDefault(string kind)
    {
        LayerEffectModel effect = kind switch
        {
            InnerShadow => new InnerShadowEffectModel(),
            DropShadow => new DropShadowEffectModel(),
            LayerBlur => new LayerBlurEffectModel(),
            BackgroundBlur => new BackgroundBlurEffectModel(),
            Noise => new NoiseEffectModel(),
            Texture => new TextureEffectModel(),
            Glass => new GlassEffectModel(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown layer effect kind."),
        };
        effect.Id = Guid.NewGuid().ToString("N");
        effect.Enabled = true;
        return effect;
    }

    public static LayerEffectModel ChangeKind(LayerEffectModel current, string kind)
    {
        if (string.Equals(KindOf(current), kind, StringComparison.Ordinal))
            return current;

        LayerEffectModel next = CreateDefault(kind);
        next.Id = string.IsNullOrWhiteSpace(current.Id) ? next.Id : current.Id;
        next.Enabled = current.Enabled ?? true;
        CopySharedFields(current, next);
        return next;
    }

    public static DropShadowEffectModel FromLegacyShadow(LayerShadowModel shadow)
    {
        ArgumentNullException.ThrowIfNull(shadow);
        double radians = shadow.Angle * Math.PI / 180d;
        return new DropShadowEffectModel
        {
            Id = string.IsNullOrWhiteSpace(shadow.Id) ? Guid.NewGuid().ToString("N") : shadow.Id,
            Enabled = shadow.Enabled,
            Color = string.IsNullOrWhiteSpace(shadow.Color) ? "#000000" : shadow.Color,
            Opacity = shadow.Opacity,
            OffsetX = Math.Cos(radians) * shadow.Offset,
            OffsetY = Math.Sin(radians) * shadow.Offset,
            Blur = Math.Max(0, shadow.Radius),
            Spread = 0,
        };
    }

    public static void ProjectDropShadows(SlideLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        layer.Effects ??= [];
        var shadows = new List<LayerShadowModel>();
        foreach (LayerEffectModel effect in layer.Effects)
        {
            if (effect is not DropShadowEffectModel drop)
                continue;

            double offset = Math.Sqrt((drop.OffsetX * drop.OffsetX) + (drop.OffsetY * drop.OffsetY));
            double angle = offset <= double.Epsilon
                ? 0
                : Math.Atan2(drop.OffsetY, drop.OffsetX) * 180d / Math.PI;
            shadows.Add(new LayerShadowModel
            {
                Id = string.IsNullOrWhiteSpace(drop.Id) ? Guid.NewGuid().ToString("N") : drop.Id,
                Enabled = drop.Enabled ?? true,
                Color = drop.Color,
                Opacity = drop.Opacity,
                Angle = angle,
                Offset = offset,
                Radius = Math.Max(0, drop.Blur),
            });
        }

        layer.Shadows = shadows;
        layer.Shadow = shadows.Count > 0 ? shadows[0] : null;
    }

    private static void CopySharedFields(LayerEffectModel current, LayerEffectModel next)
    {
        if (current is ILayerShadowEffect fromShadow && next is ILayerShadowEffect toShadow)
        {
            toShadow.Color = fromShadow.Color;
            toShadow.Opacity = fromShadow.Opacity;
            toShadow.OffsetX = fromShadow.OffsetX;
            toShadow.OffsetY = fromShadow.OffsetY;
            toShadow.Blur = fromShadow.Blur;
            toShadow.Spread = fromShadow.Spread;
            return;
        }

        if (current is BlurEffectModel fromBlur && next is BlurEffectModel toBlur)
        {
            toBlur.BlurType = fromBlur.BlurType;
            toBlur.Radius = fromBlur.Radius;
            toBlur.StartRadius = fromBlur.StartRadius;
            return;
        }

        if (current is NoiseEffectModel noise && next is TextureEffectModel texture)
        {
            texture.SizeX = noise.SizeX;
            texture.SizeY = noise.SizeY;
            return;
        }

        if (current is TextureEffectModel fromTexture && next is NoiseEffectModel toNoise)
        {
            toNoise.SizeX = fromTexture.SizeX;
            toNoise.SizeY = fromTexture.SizeY;
            return;
        }

        if (current is TextureEffectModel textured && next is GlassEffectModel glass)
            glass.Frost = textured.Radius;
    }

    private static int Count(IReadOnlyList<LayerEffectModel> effects, string kind)
    {
        int count = 0;
        foreach (LayerEffectModel effect in effects)
        {
            if (string.Equals(KindOf(effect), kind, StringComparison.Ordinal))
                count++;
        }

        return count;
    }

    private static int Cap(string kind) => kind switch
    {
        DropShadow => 8,
        InnerShadow => 8,
        LayerBlur => 1,
        BackgroundBlur => 1,
        Noise => 2,
        Texture => 1,
        Glass => 1,
        _ => 0,
    };
}
