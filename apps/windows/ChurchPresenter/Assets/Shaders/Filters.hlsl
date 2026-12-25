// The filters of the app. A line "//# Name | Category | note" starts each one. Category is a group in the menu.

//# Blur | Blur | Soft focus
input float Radius = 12 (0 to 80);

float4 Draw(float2 uv)
{
    float4 sum = PictureEdge(uv);
    float total = 1;
    for (int i = 1; i < 72; i++)
    {
        float r = sqrt(i / 72.0), a = i * 2.39996, w = exp(-r * r * 2);
        sum += Picture(uv + float2(cos(a), sin(a)) * r * Radius * 1.4 * Unit) * w;
        total += w;
    }
    return sum / total;
}

//# Motion blur | Blur | A blur in one direction
input float Length = 60 (0 to 300);
input float Angle = 0 (-180 to 180);

float4 Draw(float2 uv)
{
    float2 way = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)) * Length * Unit;
    float4 sum = 0;
    for (int i = 0; i < 40; i++) sum += Picture(uv + way * (i / 39.0 - 0.5));
    return sum / 40;
}

//# Zoom blur | Blur | Rays out of the middle
input float Strength = 0.2 (0 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 center = lerp(Box.xy, Box.zw, float2(CenterX, CenterY));
    float4 sum = 0;
    float total = 0;
    for (int i = 0; i < 40; i++)
    {
        float k = i / 39.0, w = 1 - k * 0.8;
        sum += Picture(lerp(uv, center, k * Strength)) * w;
        total += w;
    }
    return sum / total;
}

//# Sharpen | Blur | Clearer edges
input float Strength = 0.6 (0 to 3);

float4 Draw(float2 uv)
{
    float4 c = PictureEdge(uv);
    float2 d = Unit * 1.5;
    float4 near = (PictureEdge(uv + float2(d.x, 0)) + PictureEdge(uv - float2(d.x, 0)) + PictureEdge(uv + float2(0, d.y)) + PictureEdge(uv - float2(0, d.y))) / 4;
    return float4(clamp(c.rgb + (c.rgb - near.rgb) * Strength * 2, 0, c.a), c.a);
}

//# Adjust color | Color | Brightness, contrast, saturation and hue
input float Brightness = 0 (-1 to 1);
input float Contrast = 0 (-1 to 1);
input float Saturation = 0 (-1 to 1);
input float Hue = 0 (-180 to 180);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float3 v = c.rgb / max(c.a, 0.001);
    float s, k;
    sincos(Hue * PI / 180, s, k);
    float3 axis = 0.57735;
    v = v * k + cross(axis, v) * s + axis * dot(axis, v) * (1 - k);
    v = lerp(Luma(v), v, 1 + Saturation);
    v = (v - 0.5) * (Contrast < 0 ? 1 + Contrast : 1 + Contrast * 3) + 0.5 + Brightness;
    return float4(saturate(v) * c.a, c.a);
}

//# Black and white | Color | Takes the color away
input float Amount = 1 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    return float4(lerp(c.rgb, Luma(c.rgb), Amount), c.a);
}

//# Duotone | Color | Two colors for dark and light
input color Dark = #1E1B4B;
input color Light = #FDE68A;
input float Amount = 1 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float l = saturate(Luma(c.rgb / max(c.a, 0.001)));
    return float4(lerp(c.rgb, lerp(Dark.rgb, Light.rgb, l) * c.a, Amount), c.a);
}

//# Color wash | Color | One color over the picture
input color Tint = #2563EB;
input float Amount = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    return float4(lerp(c.rgb, Tint.rgb * c.a, Amount), c.a);
}

//# Gradient | Color | Fills the object with two colors
input color Start = #FDE68A;
input color End = #F472B6;
input float Angle = 90 (-180 to 180);
input float Drift = 0 (0 to 2);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float2 p = InBox(uv) - 0.5, way = float2(cos(Angle * PI / 180), sin(Angle * PI / 180));
    float t = dot(p, way) + 0.5 + Drift * Time * 0.2;
    if (Drift > 0) t = 0.5 - 0.5 * cos(t * PI * 2);
    return float4(lerp(Start.rgb, End.rgb, saturate(t)) * c.a, c.a);
}

//# Invert | Color | The opposite colors
input float Amount = 1 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    return float4(lerp(c.rgb, c.a - c.rgb, Amount), c.a);
}

//# Posterize | Color | A few flat colors
input float Levels = 5 (2 to 16);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float n = floor(Levels) - 1;
    return float4(floor(c.rgb / max(c.a, 0.001) * n + 0.5) / n * c.a, c.a);
}

//# Vignette | Light | Darker corners
input float Amount = 0.6 (0 to 1);
input float Softness = 0.6 (0.05 to 1);
input color Shade = #000000;

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float d = length(InBox(uv) - 0.5) * 1.414;
    return float4(lerp(c.rgb, Shade.rgb * c.a, smoothstep(1 - Softness, 1.05, d) * Amount), c.a);
}

//# Glow | Light | Light around bright parts
input float Radius = 30 (0 to 80);
input float Strength = 1 (0 to 3);
input color Tint = #FFFFFF;
input float Threshold = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float3 sum = 0;
    float total = 0;
    for (int i = 1; i < 72; i++)
    {
        float r = sqrt(i / 72.0), a = i * 2.39996, w = exp(-r * r * 3);
        float4 s = Picture(uv + float2(cos(a), sin(a)) * r * Radius * 1.4 * Unit);
        sum += s.rgb * smoothstep(Threshold, Threshold + 0.2, Luma(s.rgb)) * w;
        total += w;
    }
    float3 glow = sum / total * Tint.rgb * Strength;
    return float4(saturate(c.rgb + glow * (1 - c.rgb)), saturate(c.a + max(glow.r, max(glow.g, glow.b)) * (1 - c.a)));
}

//# Neon | Light | A colored light around the object
input color Light = #22D3EE;
input float Radius = 26 (0 to 80);
input float Strength = 1.4 (0 to 3);
input float Flicker = 0 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float sum = 0, total = 0;
    for (int i = 0; i < 72; i++)
    {
        float r = sqrt(i / 72.0), a = i * 2.39996, w = exp(-r * r * 3);
        sum += Picture(uv + float2(cos(a), sin(a)) * r * Radius * 1.4 * Unit).a * w;
        total += w;
    }
    float on = 1 - Flicker * step(0.72, Noise(float2(Time * 9, 1.7))) * 0.8;
    float glow = saturate(sum / total * Strength * on);
    return Over(c, float4(Light.rgb * glow, glow));
}

//# Shimmer | Light | A light that moves over the object
input color Light = #FFFFFF;
input float Speed = 0.35 (0 to 2);
input float Width = 0.15 (0.02 to 0.6);
input float Strength = 0.8 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float2 p = InBox(uv);
    float at = frac(Time * Speed) * (1.6 + Width * 2) - 0.3 - Width;
    float band = smoothstep(Width, 0, abs(p.x + (p.y - 0.5) * 0.25 - at));
    return float4(lerp(c.rgb, Light.rgb * c.a, band * Strength), c.a);
}

//# Soft shadow | Light | A shadow behind the object
input float Distance = 14 (0 to 60);
input float Angle = 45 (-180 to 180);
input float Radius = 16 (0 to 60);
input color Shade = #000000;
input float Strength = 0.7 (0 to 1);

float4 Draw(float2 uv)
{
    float2 away = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)) * Distance * Unit;
    float sum = 0, total = 0;
    for (int i = 0; i < 56; i++)
    {
        float r = sqrt(i / 56.0), a = i * 2.39996, w = exp(-r * r * 2);
        sum += Picture(uv - away + float2(cos(a), sin(a)) * r * Radius * 1.4 * Unit).a * w;
        total += w;
    }
    float s = sum / total * Strength;
    return Over(Picture(uv), float4(Shade.rgb * s, s));
}

//# Outline | Light | A line around the object
input float Width = 6 (0 to 30);
input color Line = #000000;

float4 Draw(float2 uv)
{
    float edge = 0;
    for (int i = 0; i < 32; i++)
    {
        float a = i * PI / 16;
        edge = max(edge, Picture(uv + float2(cos(a), sin(a)) * Width * Unit).a);
        edge = max(edge, Picture(uv + float2(cos(a), sin(a)) * Width * 0.5 * Unit).a);
    }
    return Over(Picture(uv), float4(Line.rgb * edge, edge));
}

//# Wave | Shape | Bends like cloth
input float Strength = 10 (0 to 60);
input float Length = 260 (40 to 1000);
input float Speed = 0.4 (0 to 2);

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    float t = Time * Speed * 4;
    return Picture(uv + float2(sin(p.y / Length * 6.28 + t), cos(p.x / Length * 6.28 + t * 0.8)) * Strength * Unit);
}

//# Heat haze | Shape | Air that moves
input float Strength = 8 (0 to 40);
input float Speed = 0.5 (0 to 2);

float4 Draw(float2 uv)
{
    float2 p = uv / Unit / 60;
    float t = Time * Speed * 3;
    return Picture(uv + (float2(Noise(p + float2(0, t)), Noise(p * 1.3 + float2(5, t * 1.2))) - 0.5) * 2 * Strength * Unit);
}

//# Color split | Shape | Red and blue move apart
input float Distance = 6 (0 to 60);
input float Angle = 0 (-180 to 180);
input float Shake = 0 (0 to 1);

float4 Draw(float2 uv)
{
    float k = 1 + Shake * (Noise(float2(Time * 14, 3)) * 4 - 2);
    float2 d = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)) * Distance * k * Unit;
    float4 r = Picture(uv + d), g = Picture(uv), b = Picture(uv - d);
    return float4(r.r, g.g, b.b, max(g.a, max(r.a, b.a)));
}

//# Pixelate | Shape | Large pixels
input float Block = 24 (2 to 200);

float4 Draw(float2 uv)
{
    float2 cell = Block * Unit, at = (floor(uv / cell) + 0.5) * cell;
    return (Picture(at) + Picture(at + cell * float2(0.25, 0.25)) + Picture(at + cell * float2(-0.25, 0.25)) + Picture(at + cell * float2(0.25, -0.25)) + Picture(at - cell * 0.25)) / 5;
}

//# Mirror | Shape | One half shows the other
input choice Side = Left (Left, Right, Top, Bottom);

float4 Draw(float2 uv)
{
    float2 p = InBox(uv);
    if (Side < 0.5) p.x = min(p.x, 1 - p.x);
    else if (Side < 1.5) p.x = max(p.x, 1 - p.x);
    else if (Side < 2.5) p.y = min(p.y, 1 - p.y);
    else p.y = max(p.y, 1 - p.y);
    return Picture(lerp(Box.xy, Box.zw, p));
}

//# Kaleidoscope | Shape | Turns the picture into a star
input float Parts = 6 (2 to 16);
input float Speed = 0.1 (0 to 1);
input float Zoom = 1 (0.3 to 3);

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) * float2(Aspect, 1);
    float part = PI / floor(Parts), a = atan2(p.y, p.x) + Time * Speed, r = length(p) / Zoom;
    a = abs(frac(a / (2 * part)) * 2 * part - part);
    float2 q = float2(cos(a), sin(a)) * r / float2(Aspect, 1) + 0.5;
    return PictureEdge(1 - abs(1 - frac(q / 2) * 2));
}

//# Film grain | Texture | Fine moving grain
input float Strength = 0.15 (0 to 1);
input float Grain = 2 (1 to 8);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float n = Hash(floor(uv / Unit / Grain) + floor(Time * 24) * 1.37) - 0.5;
    return float4(clamp(c.rgb + n * Strength * c.a, 0, c.a), c.a);
}

//# Halftone | Texture | Dots as in a newspaper
input float Dot = 12 (4 to 60);
input float Angle = 25 (-90 to 90);
input color Ink = #0F172A;
input color Paper = #F8FAFC;

float4 Draw(float2 uv)
{
    float2 p = Turn(uv / Unit, Angle * PI / 180) / Dot, middle = Turn((floor(p) + 0.5) * Dot, -Angle * PI / 180) * Unit;
    float4 c = PictureEdge(middle);
    float r = sqrt(1 - saturate(Luma(c.rgb / max(c.a, 0.001)))) * 0.72;
    float a = Picture(uv).a;
    return float4(lerp(Paper.rgb, Ink.rgb, smoothstep(r + 0.06, r - 0.06, length(frac(p) - 0.5))) * a, a);
}

//# Screen lines | Texture | The lines of an old screen
input float Strength = 0.35 (0 to 1);
input float Lines = 4 (2 to 20);

float4 Draw(float2 uv)
{
    float2 p = uv - 0.5;
    float4 c = Picture(0.5 + p * (1 + dot(p, p) * 0.06 * Strength));
    float bar = 0.5 + 0.5 * cos(uv.y / Unit.y / Lines * PI * 2 + Time * 3);
    return float4(c.rgb * (1 - Strength * bar), c.a);
}

//# Clouds in shape | Texture | Moving color inside the object
input color Low = #7C3AED;
input color High = #22D3EE;
input float Scale = 1.5 (0.2 to 8);
input float Speed = 0.4 (0 to 2);

float4 Draw(float2 uv)
{
    float a = Picture(uv).a;
    float2 p = uv / Unit / 400 * Scale;
    float n = Fbm(p + Fbm(p + Time * Speed * 0.3) * 1.6);
    return float4(lerp(Low.rgb, High.rgb, smoothstep(0.25, 0.7, n)) * a, a);
}
