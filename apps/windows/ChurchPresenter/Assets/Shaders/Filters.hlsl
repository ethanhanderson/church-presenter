// The filters of the app. A line "//# Name | Category | note" starts each one. Category is a group in the menu.

//# Blur | Blur | Soft focus
input float Radius = 12 (0 to 80);

float4 Draw(float2 uv) { return Soft(uv, Radius); }

//# Motion blur | Blur | A blur in one direction
input float Length = 60 (0 to 300);
input float Angle = 0 (-180 to 180);

float4 Draw(float2 uv)
{
    float2 way = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)) * Length * Unit;
    // Each pixel starts at another place, so the few reads do not show as copies of the picture.
    float start = Hash(uv * Size);
    float4 sum = 0;
    for (int i = 0; i < 20; i++) sum += Picture(uv + way * ((i + start) / 20 - 0.5));
    return sum / 20;
}

//# Zoom blur | Blur | Rays out of the middle
input float Strength = 0.2 (0 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 center = lerp(Box.xy, Box.zw, float2(CenterX, CenterY));
    float start = Hash(uv * Size);
    float4 sum = 0;
    float total = 0;
    for (int i = 0; i < 20; i++)
    {
        float k = (i + start) / 20, w = 1 - k * 0.8;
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

//# Spin blur | Blur | A blur that turns around a point
input float Angle = 14 (0 to 90);
input float SharpMiddle = 0.15 (0 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 center = lerp(Box.xy, Box.zw, float2(CenterX, CenterY)), p = (uv - center) / Unit;
    float inner = SharpMiddle * 540, whole = Angle * PI / 180 * smoothstep(inner * 0.5, inner + 1, length(p));
    float start = Hash(uv * Size);
    float4 sum = 0;
    for (int i = 0; i < 20; i++) sum += Picture(center + Turn(p, whole * ((i + start) / 20 - 0.5)) * Unit);
    return sum / 20;
}

//# Lens blur | Blur | Out of focus, and bright points become discs
input float Radius = 26 (0 to 80);
input choice Opening = Round (Round, Hexagon);
input float Highlights = 0.5 (0 to 1);

// A bright point must count more before the blur, or it is gone when the picture is small. Alpha keeps how much a place counts.
// Words have one color and need their alpha, so they stay as they are.
float4 Soften(float2 uv)
{
    float4 c = Picture(uv);
    float most = 1 + Highlights * 6, bright = smoothstep(0.75, 1, Luma(c.rgb));
    return Hold < 0.5 ? c : c * (1 + Highlights * 6 * bright * bright) / most;
}

// One read of a level of Soft. The level is about as soft as the gap between two reads, so they do not show as dots.
float4 Near(float2 uv, float4 level) { return _read2(clamp(saturate(uv) * level.zw, 0.5, level.zw - 0.5) + level.xy); }

float4 Draw(float2 uv)
{
    float wide = Radius * Unit.y * Size.y;
    float4 level = _level[(int)clamp(floor(log2(max(wide * 0.2, 0.01)) + 0.5), 0, 6)], sum = 0, sharp = PictureEdge(uv);
    // A small random step hides the pixels of the small level.
    float2 off = (Hash2(uv * Size) - 0.5) * 0.8 / level.zw;
    for (int i = 0; i < 23; i++)
    {
        // One read in the middle, a ring of 7 and a ring of 15 fill the opening of the lens evenly.
        float a = i < 8 ? i * 0.8976 : i * 0.41888 + 0.2, r = i < 1 ? 0 : i < 8 ? 0.44 : 0.86;
        if (Opening > 0.5) r *= 0.95 / cos((frac(a / 1.0472) - 0.5) * 1.0472);
        sum += Near(uv + off + float2(cos(a), sin(a)) * r * Radius * Unit, level);
    }
    float4 c = Hold < 0.5 ? sum / 23 : float4(sum.rgb / max(sum.a, 0.001), 1) * sharp.a;
    return lerp(sharp, c, saturate(wide / 3));
}

//# Color blur | Blur | Red, green and blue get a blur of their own
input float Red = 0 (0 to 80);
input float Green = 10 (0 to 80);
input float Blue = 24 (0 to 80);

float4 Draw(float2 uv)
{
    float4 r = Soft(uv, Red), g = Soft(uv, Green), b = Soft(uv, Blue);
    return float4(r.r, g.g, b.b, max(r.a, max(g.a, b.a)));
}

//# Frosted | Blur | Seen through a rough window
input float Strength = 14 (0 to 80);
input float Grain = 2 (1 to 12);

float4 Draw(float2 uv)
{
    float2 h = Hash2(floor(uv / Unit / Grain));
    float2 way = float2(cos(h.x * 2 * PI), sin(h.x * 2 * PI)) * sqrt(h.y);
    return Soft(uv + way * Strength * Unit, Strength * 0.35);
}

//# Side blur | Blur | Sharp on one side, soft on the other
input float Radius = 40 (0 to 120);
input float Angle = 0 (-180 to 180);
input float Start = 0.4 (0 to 1);
input float Length = 0.5 (0.02 to 1);

float4 Draw(float2 uv)
{
    float2 way = float2(cos(Angle * PI / 180), sin(Angle * PI / 180));
    float t = dot(InBox(uv) - 0.5, way) / (abs(way.x) + abs(way.y)) + 0.5;
    return Soft(uv, Radius * smoothstep(Start, Start + Length, t));
}

//# Tilt shift | Blur | A sharp band, and a blur on both sides of it
input float Radius = 30 (0 to 100);
input float Center = 0.5 (0 to 1);
input float Width = 0.25 (0 to 1);
input float Falloff = 0.3 (0.02 to 1);
input float Angle = 0 (-90 to 90);

float4 Draw(float2 uv)
{
    float high = (Box.w - Box.y) / Unit.y;
    float2 p = (uv - float2((Box.x + Box.z) * 0.5, lerp(Box.y, Box.w, Center))) / Unit / high;
    float far = abs(Turn(p, -Angle * PI / 180).y);
    return Soft(uv, Radius * smoothstep(Width * 0.5, Width * 0.5 + Falloff, far));
}

//# Adjust color | Color | Brightness, contrast, saturation and hue
input float Brightness = 0 (-1 to 1);
input float Contrast = 0 (-1 to 1);
input float Saturation = 0 (-1 to 1);
input float Hue = 0 (-180 to 180);
input float Exposure = 0 (-3 to 3);
input float Vibrance = 0 (-1 to 1);
input float Warmth = 0 (-1 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float3 v = c.rgb / max(c.a, 0.001);
    // One step of a camera is twice the light. The numbers of a picture are about light to the power 1 / 2.2.
    v *= exp2(Exposure / 2.2) * (1 + float3(Warmth * 0.2, abs(Warmth) * -0.07, Warmth * -0.28));
    float s, k;
    sincos(Hue * PI / 180, s, k);
    float3 axis = 0.57735;
    v = v * k + cross(axis, v) * s + axis * dot(axis, v) * (1 - k);
    // Vibrance leaves strong colors alone.
    float pale = 1 - saturate(max(v.r, max(v.g, v.b)) - min(v.r, min(v.g, v.b)));
    v = lerp(Luma(v), v, (1 + Saturation) * (1 + Vibrance * pale));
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

//# Film look | Color | The colors of film, with a red glow at bright edges
input choice Look = Golden (Golden, Cinema, Faded, Vivid, Evening, Silver);
input float Strength = 1 (0 to 1);
input float RedGlow = 0.3 (0 to 1);
input float Sway = 0 (0 to 1);

// For each look: the color of black, the color of white, and the light in the middle of the three layers.
static const float3 Blacks[6] = { float3(0.05, 0.03, 0.02), float3(0.0, 0.035, 0.055), float3(0.13, 0.12, 0.14), float3(0.0, 0.0, 0.01), float3(0.01, 0.02, 0.07), float3(0.03, 0.03, 0.03) };
static const float3 Whites[6] = { float3(1.0, 0.97, 0.87), float3(1.0, 0.965, 0.89), float3(0.97, 0.94, 0.88), float3(1.0, 1.0, 0.97), float3(0.9, 0.95, 1.0), float3(0.98, 0.97, 0.95) };
static const float3 Middles[6] = { float3(0.86, 0.96, 1.12), float3(0.95, 1.0, 1.06), float3(0.92, 0.95, 0.98), float3(1.0, 1.02, 1.04), float3(1.2, 1.08, 0.92), float3(1.0, 1.0, 1.0) };
// Contrast, saturation, how much a layer takes from its neighbours, and how far dark and light parts go to other colors.
static const float4 Ways[6] = { float4(0.35, 1.05, 0.08, 0.05), float4(0.55, 0.95, 0.12, 0.11), float4(0.0, 0.72, 0.1, 0.03), float4(0.65, 1.35, 0.02, 0.0), float4(0.35, 0.85, 0.1, 0.02), float4(0.6, 0.0, 0.0, 0.0) };

float4 Soften(float2 uv)
{
    float4 s = Picture(uv);
    return s * smoothstep(0.6, 0.95, Luma(s.rgb));
}

float4 Draw(float2 uv)
{
    // A projector does not hold the film quite still.
    float2 shake = float2(Noise(float2(Time * 3, 1.5)), Noise(float2(Time * 3, 8.5))) - 0.5;
    uv += shake * Sway * 10 * Unit;
    int n = (int)(Look + 0.5);
    float4 c = Picture(uv), how = Ways[n];
    float3 v = saturate(c.rgb / max(c.a, 0.001)), old = v;
    v = lerp(v, (v.gbr + v.brg) * 0.5, how.z);
    v = pow(max(v, 0.0001), Middles[n]);
    v = lerp(v, v * v * (3 - 2 * v), how.x);
    float l = Luma(v);
    v = lerp(l, v, how.y);
    // Dark parts go to blue-green and light parts to orange.
    v += float3(-1, 0.15, 0.75) * how.w * (1 - l) * (1 - l) * sqrt(l) * 1.6 + float3(0.8, 0.15, -0.9) * how.w * l * l * (1 - l) * 3;
    v = Blacks[n] + saturate(v) * (Whites[n] - Blacks[n]);
    c.rgb = lerp(old, v, Strength) * c.a;
    // A film without colors has a gray glow.
    float3 glow = Soft(uv, 30).rgb * (how.y > 0 ? float3(1, 0.34, 0.14) : 0.45) * RedGlow * 0.9;
    return float4(saturate(c.rgb + glow * (1 - c.rgb)), saturate(c.a + glow.r * (1 - c.a)));
}

//# Solarize | Color | Bright parts turn dark, as in an old darkroom
input float Threshold = 0.55 (0.05 to 0.95);
input float Softness = 0.15 (0 to 1);
input float Amount = 1 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float3 v = saturate(c.rgb / max(c.a, 0.001));
    float w = 0.02 + Softness * 0.4;
    float3 turned = lerp(v, 1 - v, smoothstep(Threshold - w, Threshold + w, Luma(v)));
    return float4(lerp(v, turned, Amount) * c.a, c.a);
}

//# Three colors | Color | Own colors for dark, middle and light
input color Dark = #1E1B4B;
input color Middle = #C2557A;
input color Light = #FDE9C8;
input float Midpoint = 0.5 (0.05 to 0.95);
input float Drift = 0 (0 to 2);
input float Amount = 1 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float l = saturate(Luma(c.rgb / max(c.a, 0.001)));
    // The colors go there and back, so a drift has no jump.
    l = 1 - abs(1 - frac((l + Drift * Time * 0.1) / 2) * 2);
    float t = l < Midpoint ? 0.5 * l / Midpoint : 0.5 + 0.5 * (l - Midpoint) / (1 - Midpoint);
    return float4(lerp(c.rgb, Ramp(t, Dark.rgb, Middle.rgb, Light.rgb) * c.a, Amount), c.a);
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

// Only the bright parts go into the blur.
float4 Soften(float2 uv)
{
    float4 s = Picture(uv);
    return s * smoothstep(Threshold, Threshold + 0.2, Luma(s.rgb));
}

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    // Below this width Soft mixes in the picture itself, with its dark parts.
    float least = 2.2 / (Unit.y * Size.y);
    float3 glow = Soft(uv, max(Radius * 0.87, least)).rgb * Tint.rgb * Strength;
    return float4(saturate(c.rgb + glow * (1 - c.rgb)), saturate(c.a + max(glow.r, max(glow.g, glow.b)) * (1 - c.a)));
}

//# Color split | Light | Red and blue move apart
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

//# Lens flare | Light | The sun in the glass of a camera
input float LightX = 0.72 (0 to 1);
input float LightY = 0.3 (0 to 1);
input float Strength = 1 (0 to 2);
input float Rays = 0.5 (0 to 1);
input float Spots = 0.5 (0 to 1);
input float Streak = 0.35 (0 to 1);
input color Tint = #FFE8C2;

// The spots in the glass: the place on the line through the middle, the size, how bright it is, and how much of it is a ring.
static const float4 Glass[7] = { float4(0.45, 0.05, 0.5, 0.2), float4(0.8, 0.025, 0.9, 0), float4(1.18, 0.09, 0.35, 0.6), float4(1.42, 0.035, 0.7, 0.1), float4(1.62, 0.15, 0.3, 0.85), float4(1.95, 0.06, 0.5, 0.3), float4(2.3, 0.22, 0.22, 0.9) };
static const float3 Stain[7] = { float3(1, 0.7, 0.35), float3(0.5, 0.9, 1), float3(0.45, 1, 0.65), float3(1, 0.55, 0.4), float3(0.5, 0.6, 1), float3(1, 0.85, 0.4), float3(0.75, 0.5, 1) };

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float2 wide = float2(Aspect, 1), sun = lerp(Box.xy, Box.zw, float2(LightX, LightY)), p = (uv - sun) * wide, line_ = (lerp(Box.xy, Box.zw, 0.5) - sun) * wide;
    float r = length(p), t = fmod(Time, 6283.185);
    float2 way = p / max(r, 0.0001);
    float a = atan2(way.y, way.x + 0.00001);
    float breath = 1 + 0.06 * sin(t * 0.6) + 0.04 * sin(t * 0.93);
    // The middle, the soft light around it, and a thin ring with the colors of a rainbow.
    float3 light = Tint.rgb * (exp(-r * r * 900) * 1.5 + 0.35 * exp(-r * 9) + 0.16 * exp(-r * 2.6)) * breath;
    float3 ring = (r - float3(0.33, 0.318, 0.306)) / 0.016;
    light += exp(-ring * ring) * 0.14 * smoothstep(-0.4, 0.9, dot(way, line_) / max(length(line_), 0.0001));
    // Two turning sets of rays, long and short ones.
    float star = pow(abs(cos(a * 4 + t * 0.03)), 60) + 0.6 * pow(abs(cos(a * 7 - t * 0.021 + 0.7)), 90) + 0.25 * Noise(float2(way * 6 + t * 0.05));
    light += Tint.rgb * star * Rays * 0.6 * exp(-r * 6.5) * breath;
    light += lerp(Tint.rgb, float3(0.55, 0.75, 1), 0.6) * Streak * (exp(-abs(p.y) * 160) * 0.9 + exp(-abs(p.y) * 34) * 0.2) * exp(-abs(p.x) * 2.4);
    [unroll] for (int i = 0; i < 7; i++)
    {
        float d = length(p - line_ * Glass[i].x) / Glass[i].y;
        float disc = smoothstep(1, 0.86, d) * lerp(1, smoothstep(0.55, 1, d), Glass[i].w);
        light += Stain[i] * disc * Glass[i].z * Spots * 0.6;
    }
    light = saturate(1 - exp(-light * Strength)) * lerp(Room(uv), 1, c.a);
    return float4(c.rgb + light * (1 - c.rgb), c.a + max(light.r, max(light.g, light.b)) * (1 - c.a));
}

//# Light leak | Light | Warm light that falls into the camera
input choice Side = Right (Left, Right, Top, Bottom);
input float Strength = 0.6 (0 to 1);
input float Spread = 0.45 (0.1 to 1);
input float Speed = 0.4 (0 to 2);
input color Hot = #FFF1C9;
input color Warm = #FF8A2B;
input color Far = #B32D5C;

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float2 p = Lay(InBox(uv), Side);
    float t = fmod(Time * Speed, 5000);
    // Slow noise bends the edge of the light, and a second one makes soft bands in it.
    float bend = Fbm(float2(p.y * 1.7 + t * 0.11, t * 0.17)) - 0.5, slow = Noise(float2(t * 0.35, 3.7));
    float reach = Spread * (0.75 + 0.35 * slow) + bend * 0.75 * Spread, near = 1 - p.x / max(reach * 1.5, 0.02);
    float band = Noise(float2(p.y * 3.1 - p.x * 1.3 + t * 0.23, t * 0.13 + 20));
    float heat = saturate(near) * (0.72 + 0.5 * band);
    heat = saturate(heat * heat * (3 - 2 * saturate(heat)) + 0.35 * saturate(near) * smoothstep(0.55, 0.9, band)) * Strength * 1.25;
    float3 light = heat < 0.45 ? Warm.rgb * 0.92 * heat / 0.45 : lerp(Warm.rgb * 0.92, Hot.rgb, saturate((heat - 0.45) / 0.6));
    light = lerp(light, Far.rgb * heat * 1.5, smoothstep(0.42, 0.05, heat));
    light = saturate(Unband(light, uv)) * smoothstep(0, 0.03, heat);
    // Bright parts cannot get brighter, so they take the color of the light.
    float3 v = c.rgb * lerp(1, light / max(max(light.r, max(light.g, light.b)), 0.001), saturate(heat * 1.4) * 0.55);
    return float4(v + light * (c.a - v), c.a);
}

//# Sparkle | Light | Small stars on the bright parts
input float Spacing = 90 (30 to 300);
input float Strength = 1 (0 to 2);
input float Threshold = 0.72 (0 to 1);
input float Length = 1.2 (0.3 to 2);
input float Speed = 0.6 (0 to 3);
input color Light = #FFF7E0;

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float2 p = uv / Unit;
    float t = fmod(Time * Speed, 6283.185), sum = 0, shade = 0;
    // Two grids, so that the stars never stand in rows. A pixel reads the four places around it.
    [unroll] for (int i = 0; i < 8; i++)
    {
        float cell = i < 4 ? Spacing : Spacing * 0.63;
        float2 q = p / cell + (i < 4 ? 0 : 7.37), id = floor(q - 0.5) + float2(i % 2, (i / 2) % 2);
        float3 r = Hash3(id + (i < 4 ? 0 : 311));
        float2 at = (id + 0.5 + (r.xy - 0.5) * 0.6 - (i < 4 ? 0 : 7.37)) * cell, d = abs(p - at);
        float4 s = Picture(at * Unit);
        float seen = smoothstep(Threshold, Threshold + 0.12, sqrt(saturate(Luma(s.rgb)))) * smoothstep(0.55, 0.9, s.a + 0.35);
        float blink = pow(0.5 + 0.5 * sin(t * (0.8 + 1.2 * r.z) + r.x * 6.2832), 4) * (r.z > 0.5 ? 1 : 0.45);
        float reach = saturate(1 - length(d) / (cell * 0.5)), far = 13 * Length;
        float star = 2.2 / (1 + dot(d, d) * 0.22) + 1.4 * (exp(-d.x / far - d.y * 0.7) + exp(-d.y / far - d.x * 0.7));
        sum += star * blink * seen * reach * reach;
        shade += exp(-dot(d, d) / (far * far * 0.9)) * blink * seen;
    }
    // On white a star is not visible. A soft shade around it makes it one.
    c.rgb *= 1 - saturate(shade) * 0.24 * float3(0.75, 0.9, 1.2) * smoothstep(0.93, 1, Luma(c.rgb)) * saturate(Strength);
    float3 light = saturate(sum * Strength) * Light.rgb;
    return float4(c.rgb + light * (1 - c.rgb), c.a + max(light.r, max(light.g, light.b)) * (1 - c.a));
}

//# Echo | Light | Light that stays for a moment and moves away
input float Length = 0.5 (0.05 to 3);
input float Strength = 0.6 (0 to 1);
input float Grow = 0.15 (-1 to 1);
input float Rise = 0 (-1 to 1);
input color Tint = #FFFFFF;

float2 Earlier(float2 uv, float seconds)
{
    float2 middle = lerp(Box.xy, Box.zw, 0.5);
    return middle + (uv - middle) * exp2(-Grow * seconds) + float2(0, Rise * 0.4 * seconds);
}

float4 Draw(float2 uv)
{
    float4 c = Picture(uv), tint = float4(Tint.rgb, 1);
    float room = lerp(Room(uv), 1, c.a);
    float passed = min(-log2(max(Kept(1), 0.000001)), 0.25);
    float4 old = Before(Earlier(uv, passed)) * Kept(Length);
    [branch] if (old.a < 0.002)
    {
        // There is no frame before this one here, so the copies of a picture that stands still take its place.
        [unroll] for (int i = 1; i <= 12; i++)
        {
            float age = i * Length * 0.3;
            old = max(old, Picture(Earlier(uv, age)) * tint * exp2(-i * 0.3) * Strength);
        }
        return max(c, old * room);
    }
    return max(c, max(old, c * tint * Strength) * room);
}

//# Lens color | Light | Rainbow edges that grow to the corners
input float Amount = 16 (0 to 80);
input float ClearMiddle = 0.6 (0 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 c = (uv - lerp(Box.xy, Box.zw, float2(CenterX, CenterY))) / Unit, half_ = (Box.zw - Box.xy) * 0.5 / Unit;
    float r = length(c) / max(length(half_), 1);
    // Glass keeps the middle clean, and the colors part fast near the corners.
    float2 way = c / max(length(c), 0.001) * Amount * lerp(r, r * r * r, ClearMiddle) * Unit;
    float3 sum = 0, total = 0;
    float a = 0;
    [unroll] for (int i = 0; i < 12; i++)
    {
        float k = (i + 0.5) / 12;
        float3 w = saturate(1 - abs(k - float3(0.12, 0.5, 0.88)) * float3(2.4, 2.8, 2.4));
        float4 s = PictureEdge(uv + way * (0.5 - k) * 2);
        sum += s.rgb * w;
        total += w;
        a += s.a / 12;
    }
    sum /= total;
    a = saturate(max(a, max(sum.r, max(sum.g, sum.b))));
    return float4(min(sum, a), a);
}

//# Lens finish | Light | Bent edges, color, darker corners and grain
input float Bend = 0.3 (0 to 1);
input float ColorEdges = 0.35 (0 to 1);
input float Corners = 0.4 (0 to 1);
input float Grain = 0.25 (0 to 1);
input float Haze = 0.2 (0 to 1);

float4 Draw(float2 uv)
{
    float2 size = Box.zw - Box.xy, c = InBox(uv) - 0.5, round_ = c * float2(1, size.y / Unit.y / max(size.x / Unit.x, 1));
    float r = dot(round_, round_), k = Bend * 0.55;
    // The corners stay in the corners, so there is no empty place.
    float far = 0.25 + 0.25 * pow(size.y / Unit.y / max(size.x / Unit.x, 1), 2);
    c *= (1 + k * r) / (1 + k * far);
    float3 sum = 0, total = 0;
    float a = 0;
    [unroll] for (int i = 0; i < 7; i++)
    {
        float s = i / 6.0;
        float3 w = saturate(1 - abs(s - float3(0, 0.5, 1)) * float3(2.2, 2.6, 2.2));
        float4 v = PictureEdge(lerp(Box.xy, Box.zw, 0.5 + c * (1 + ColorEdges * 0.055 * (s - 0.5) * (0.1 + 3.6 * r))));
        sum += v.rgb * w;
        total += w;
        a += v.a / 7;
    }
    sum /= total;
    a = saturate(max(a, max(sum.r, max(sum.g, sum.b))));
    float3 haze = Haze > 0 ? Soft(lerp(Box.xy, Box.zw, 0.5 + c), 70).rgb : 0;
    sum += haze * haze * Haze * 0.5 * a * (1 - sum);
    sum *= lerp(1, pow(max(1 - r * 1.5, 0), 2), Corners);
    float2 at = floor(uv / Unit / 1.5) + floor(frac(floor(fmod(Time, 256) * 24) * float2(0.7548, 0.5698)) * float2(400, 700));
    float3 g = Hash3(at) - 0.5;
    sum += (g.x * 0.75 + g * 0.35) * Grain * 0.3 * (1.1 - 0.6 * Luma(sum)) * a;
    return float4(clamp(sum, 0, a), a);
}

//# Neon | Words | A colored light around the object
input color Light = #22D3EE;
input float Radius = 26 (0 to 80);
input float Strength = 1.4 (0 to 3);
input float Flicker = 0 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float on = 1 - Flicker * step(0.72, Noise(float2(Time * 9, 1.7))) * 0.8;
    float glow = saturate(Soft(uv, Radius * 0.87).a * Strength * on);
    return Over(c, float4(Light.rgb * glow, glow));
}

//# Shimmer | Words | A light that moves over the object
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

//# Soft shadow | Words | A shadow behind the object
input float Distance = 14 (0 to 60);
input float Angle = 45 (-180 to 180);
input float Radius = 16 (0 to 60);
input color Shade = #000000;
input float Strength = 0.7 (0 to 1);

float4 Draw(float2 uv)
{
    float2 away = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)) * Distance * Unit;
    float s = Soft(uv - away, Radius).a * Strength;
    return Over(Picture(uv), float4(Shade.rgb * s, s));
}

//# Inner shadow | Words | A shadow inside the edge, as if the object was cut out
input float Distance = 8 (0 to 60);
input float Angle = 45 (-180 to 180);
input float Radius = 10 (0 to 60);
input color Shade = #000000;
input float Strength = 0.7 (0 to 1);

float4 Draw(float2 uv)
{
    float2 away = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)) * Distance * Unit;
    float4 c = Picture(uv);
    return float4(lerp(c.rgb, Shade.rgb * c.a, (1 - Soft(uv - away, Radius).a) * Strength), c.a);
}

//# Outline | Words | A line around the object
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

//# Clouds in shape | Words | Moving color inside the object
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

//# Wave | Distort | Bends like cloth
input float Strength = 10 (0 to 60);
input float Length = 260 (40 to 1000);
input float Speed = 0.4 (0 to 2);

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    float t = Time * Speed * 4;
    return Picture(uv + float2(sin(p.y / Length * 6.28 + t), cos(p.x / Length * 6.28 + t * 0.8)) * Strength * Unit);
}

//# Heat haze | Distort | Air that moves
input float Strength = 8 (0 to 40);
input float Speed = 0.5 (0 to 2);

float4 Draw(float2 uv)
{
    float2 p = uv / Unit / 60;
    float t = Time * Speed * 3;
    return Picture(uv + (float2(Noise(p + float2(0, t)), Noise(p * 1.3 + float2(5, t * 1.2))) - 0.5) * 2 * Strength * Unit);
}

//# Mirror | Distort | One half shows the other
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

//# Kaleidoscope | Distort | Turns the picture into a star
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

//# Shifted bars | Distort | The picture in bars that slide
input float Width = 160 (20 to 600);
input float Distance = 50 (0 to 300);
input float Angle = 0 (-90 to 90);
input float Speed = 0.3 (0 to 2);

// A picture goes on as in a mirror. Around words there is nothing.
float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float4 Bar(float2 p, float n)
{
    float2 h = Hash2(float2(n, 7));
    p.y += Distance * sin(h.x * 2 * PI + Time * Speed * (0.5 + h.y));
    return At((Box.xy + Box.zw) * 0.5 + Turn(p, Angle * PI / 180) * Unit);
}

float4 Draw(float2 uv)
{
    float2 p = Turn((uv - (Box.xy + Box.zw) * 0.5) / Unit, -Angle * PI / 180);
    float at = p.x / Width, n = floor(at + 0.5);
    // At a seam, one pixel shows both bars.
    float right = saturate((at - n + (at < n ? 0.5 : -0.5)) * Width * Unit.y * Size.y + 0.5);
    return at < n ? lerp(Bar(p, n - 1), Bar(p, n), right) : lerp(Bar(p, n), Bar(p, n + 1), right);
}

//# Curved screen | Distort | Bends the sides to you or away from you
input float Strength = 0.6 (-1 to 1);
input float FlatMiddle = 0 (0 to 0.9);
input choice Direction = Sideways (Sideways, Upward);
input float Shade = 0.3 (0 to 1);

float Rim(float2 q) { float2 w = max(fwidth(q), 0.00001), m = saturate(min(q, 1 - q) / w + 0.5); return m.x * m.y; }

float4 Draw(float2 uv)
{
    float2 p = InBox(uv) * 2 - 1;
    if (Direction > 0.5) p = p.yx;
    // The sheet is z = b u u in front of the glass, and the eye is 2.4 half screens away. This is the place on the sheet behind a pixel.
    const float eye = 2.4;
    float b = Strength * 1.1, m = abs(p.x), flat_ = 1 - FlatMiddle, past = max(m - FlatMiddle, 0);
    float inside = eye * eye * flat_ * flat_ + 4 * b * m * eye * past;
    float u = 2 * eye * past / (eye * flat_ + sqrt(max(inside, 0)));
    float x = m < FlatMiddle ? p.x : (p.x < 0 ? -1 : 1) * (FlatMiddle + u * flat_);
    float2 q = float2(x, p.y * (eye - b * u * u) / eye);
    if (Direction > 0.5) q = q.yx;
    q = lerp(Box.xy, Box.zw, q * 0.5 + 0.5);
    float4 c = PictureEdge(q) * Rim(q) * (inside > 0 ? 1 : 0);
    float slope = abs(2 * b * u);
    return float4(c.rgb * (1 - Shade * saturate(slope * slope * 0.35)), c.a);
}

//# Bulge | Distort | A magnifying glass, or a pinch
input float Strength = 0.6 (-1 to 1);
input float Radius = 480 (50 to 1200);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float4 Draw(float2 uv)
{
    float2 center = lerp(Box.xy, Box.zw, float2(CenterX, CenterY)), p = (uv - center) / Unit;
    float t = saturate(1 - dot(p, p) / (Radius * Radius));
    return At(center + p * (1 - Strength * t * t * 0.9) * Unit);
}

//# Turning rings | Distort | Rings of the picture that turn
input float Width = 110 (20 to 500);
input float Angle = 25 (0 to 180);
input float Softness = 0 (0 to 1);
input float Speed = 0.3 (0 to 2);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float Ring(float n) { float2 h = Hash2(float2(n, 3)); return Angle * PI / 180 * sin(h.x * 2 * PI + Time * Speed * (0.5 + h.y)); }

float4 Draw(float2 uv)
{
    float2 center = lerp(Box.xy, Box.zw, float2(CenterX, CenterY)), p = (uv - center) / Unit;
    float r = length(p) / Width, n = floor(r), soft = max(Softness, 1.5 / (Width * Unit.y * Size.y));
    return lerp(At(center + Turn(p, Ring(n)) * Unit), At(center + Turn(p, Ring(n + 1)) * Unit), smoothstep(1 - soft, 1, r - n));
}

//# Corner pin | Distort | Puts each corner at a place of your own
input float TopLeftX = 0.08 (-0.25 to 1.25);
input float TopLeftY = 0.12 (-0.25 to 1.25);
input float TopRightX = 0.96 (-0.25 to 1.25);
input float TopRightY = 0.02 (-0.25 to 1.25);
input float BottomRightX = 0.96 (-0.25 to 1.25);
input float BottomRightY = 0.98 (-0.25 to 1.25);
input float BottomLeftX = 0.08 (-0.25 to 1.25);
input float BottomLeftY = 0.88 (-0.25 to 1.25);

float Rim(float2 q) { float2 w = max(fwidth(q), 0.00001), m = saturate(min(q, 1 - q) / w + 0.5); return m.x * m.y; }
float Cross(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }

float4 Draw(float2 uv)
{
    float2 p0 = float2(TopLeftX, TopLeftY), p1 = float2(TopRightX, TopRightY), p2 = float2(BottomRightX, BottomRightY), p3 = float2(BottomLeftX, BottomLeftY), p = InBox(uv);
    // The map from the square to the four corners, as in every book about perspective, and then its inverse.
    float2 d1 = p1 - p2, d2 = p3 - p2, s = p0 - p1 + p2 - p3;
    float det = Cross(d1, d2);
    det = abs(det) < 0.0001 ? 0.0001 : det;
    float g = Cross(s, d2) / det, h = Cross(d1, s) / det;
    float2 a = p1 - p0 + g * p1, b = p3 - p0 + h * p3;
    float3 k = float3((b.y - p0.y * h) * p.x + (p0.x * h - b.x) * p.y + b.x * p0.y - p0.x * b.y,
                      (p0.y * g - a.y) * p.x + (a.x - p0.x * g) * p.y + p0.x * a.y - a.x * p0.y,
                      (a.y * h - b.y * g) * p.x + (b.x * g - a.x * h) * p.y + a.x * b.y - b.x * a.y);
    float2 q = k.xy / (abs(k.z) < 0.00001 ? 0.00001 : k.z);
    bool front = 1 + g * q.x + h * q.y > 0;
    q = lerp(Box.xy, Box.zw, q);
    // Four reads in a pixel keep words clean where the picture gets small.
    float2 dx = ddx(q) * 0.25, dy = ddy(q) * 0.25;
    float4 c = (PictureEdge(q + dx + dy) + PictureEdge(q + dx - dy) + PictureEdge(q - dx + dy) + PictureEdge(q - dx - dy)) / 4;
    return c * Rim(q) * (front ? 1 : 0);
}

//# Flip | Distort | Left and right, or top and bottom, change places
input choice Direction = Sideways (Sideways, Upward, Both);

float4 Draw(float2 uv)
{
    float2 p = InBox(uv);
    if (Direction < 0.5 || Direction > 1.5) p.x = 1 - p.x;
    if (Direction > 0.5) p.y = 1 - p.y;
    return Picture(lerp(Box.xy, Box.zw, p));
}

//# Liquid | Distort | The picture swims in slow water
input float Strength = 60 (0 to 300);
input float Scale = 420 (100 to 1500);
input float Speed = 0.4 (0 to 2);

float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    // The noise goes in large circles, so its numbers stay small after many hours.
    float2 p = uv / Unit / Scale, go = float2(cos(t * 0.23), sin(t * 0.31)) * 1.5;
    float2 a = float2(Waves(p + go), Waves(p + 17.3 - go.yx));
    float2 b = float2(Waves(p * 1.7 + a + go.yx * 1.3 + 41.7), Waves(p * 1.7 - a.yx + 73.1 - go));
    return At(uv + (a * 0.7 + b) * Strength * Unit);
}

//# Fluted glass | Distort | Seen through a window with ribs
input choice Ribs = Straight (Straight, Round, Wavy);
input float Width = 54 (15 to 400);
input float Strength = 0.6 (0 to 3);
input float Angle = 0 (-90 to 90);
input float Fringe = 0.25 (0 to 1);
input float Light = 0.3 (0 to 1);

float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float4 Draw(float2 uv)
{
    float angle = Angle * PI / 180;
    float2 p = Turn((uv - (Box.xy + Box.zw) * 0.5) / Unit, -angle);
    if (Ribs > 1.5) p.x += sin(p.y / 110) * 26;
    float f = (frac(p.x / Width) - 0.5) * 2, slope = Ribs > 0.5 && Ribs < 1.5 ? f * f * f : f;
    float2 bend = Turn(float2(-slope * Width * Strength * 0.5, 0), angle) * Unit;
    float4 r = At(uv + bend * (1 - Fringe * 0.3)), g = At(uv + bend), b = At(uv + bend * (1 + Fringe * 0.3));
    float4 c = float4(r.r, g.g, b.b, max(g.a, max(r.a, b.a)));
    // The light comes from the left, so each rib has a bright left side and a dark right side.
    float shine = pow(saturate(1 - abs(f + 0.62) * 1.7), 3) * Light, dark = smoothstep(0.3, 1, f) * Light * 0.55;
    c.rgb *= 1 - dark;
    return float4(c.rgb + shine * (c.a - c.rgb) * 0.8, c.a);
}

//# Glass tiles | Distort | Seen through small blocks of glass
input float Tile = 90 (20 to 400);
input float Strength = 0.25 (0 to 2);
input float Roundness = 0.3 (0 to 1);
input float Angle = 0 (-45 to 45);
input float Light = 0.35 (0 to 1);

float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float4 Draw(float2 uv)
{
    float angle = Angle * PI / 180;
    float2 p = Turn((uv - (Box.xy + Box.zw) * 0.5) / Unit, -angle), f = (frac(p / Tile + 0.5) - 0.5) * 2;
    // The middle of a block is flat, and its sides bend the light.
    float2 steep = f * lerp(abs(f), dot(f, f) * 0.75, Roundness);
    float4 c = At(uv + Turn(steep, angle) * Tile * Strength * Unit);
    float shine = dot(steep, normalize(float2(-1, -1.3))) * smoothstep(0.5, 1, max(abs(f.x), abs(f.y)));
    c.rgb *= 1 - saturate(-shine) * Light;
    return float4(c.rgb + (c.a - c.rgb) * saturate(shine) * Light * 0.8, c.a);
}

//# Tilt in space | Distort | A flat card that turns in the room
input float Sideways = 32 (-80 to 80);
input float Backward = 0 (-80 to 80);
input float Depth = 0.6 (0 to 1);
input float Zoom = 0.85 (0.3 to 3);
input float Sway = 0 (0 to 1);

float Rim(float2 q) { float2 w = max(fwidth(q), 0.00001), m = saturate(min(q, 1 - q) / w + 0.5); return m.x * m.y; }

float4 Draw(float2 uv)
{
    float2 center = (Box.xy + Box.zw) * 0.5, p = (uv - center) / Unit / Zoom;
    float2 turn = float2(Sideways + Sway * 14 * sin(Time * 0.5), Backward + Sway * 7 * sin(Time * 0.37 + 1)) * PI / 180, s, c;
    sincos(clamp(turn, -1.5, 1.5), s, c);
    // Two sides of the card, and the ray from the eye through the pixel.
    float3 across = float3(c.x, 0, s.x), down = float3(-s.x * s.y, c.y, c.x * s.y), out_ = cross(across, down);
    float eye = 900 / max(Depth, 0.05);
    float3 ray = float3(p, eye);
    float meets = dot(out_, ray);
    float3 hit = ray * (out_.z * eye / (abs(meets) < 0.001 ? 0.001 : meets)) - float3(0, 0, eye);
    float2 q = center + float2(dot(hit, across), dot(hit, down)) * Unit;
    float2 dx = ddx(q) * 0.25, dy = ddy(q) * 0.25;
    float4 color = (PictureEdge(q + dx + dy) + PictureEdge(q + dx - dy) + PictureEdge(q - dx + dy) + PictureEdge(q - dx - dy)) / 4;
    return color * Rim(q) * (meets > 0 ? 1 : 0);
}

//# Little planet | Distort | The picture bent to a circle, or a circle unrolled
input choice Form = Planet (Planet, Tunnel, Unrolled);
input float Zoom = 1 (0.3 to 3);
input float Angle = 0 (-180 to 180);
input float Speed = 0 (-1 to 1);

float4 Draw(float2 uv)
{
    float2 center = (Box.xy + Box.zw) * 0.5, wide = (Box.zw - Box.xy) / Unit;
    float whole = min(wide.x, wide.y) * 0.5 * Zoom, turn = Angle / 360 + frac(Time * Speed * 0.03);
    if (Form > 1.5)
    {
        float2 q = InBox(uv);
        float a = (q.x - 0.5 + turn) * 2 * PI;
        return Soft(center + float2(sin(a), -cos(a)) * (1 - q.y) * whole * Unit, 1);
    }
    float2 p = (uv - center) / Unit;
    float r = length(p), at = frac(atan2(p.x, -p.y) / (2 * PI) + 0.5 + turn);
    // Words keep a hole in the middle, or they get too narrow to read. A picture fills the screen to its corners.
    float high = Hold < 0.5 ? (r / whole - 0.4) / 0.6 : r / (whole * 1.9);
    if (Form < 0.5) high = 1 - high;
    // The left and the right side of a picture meet at the bottom, and there they go over into one another.
    if (Hold > 0.5) at = 0.1 + frac(at - 0.0556) * 0.9;
    // Near the middle many pixels come together, so the read gets softer.
    float soft = max(wide.x / max(2 * PI * r, 1) - 1, 0);
    float4 c = Soft(lerp(Box.xy, Box.zw, float2(at, high)), soft);
    if (Hold < 0.5) return high < -0.3 || high > 1.3 ? 0 : c;
    [branch] if (at > 0.9) c = lerp(c, Soft(lerp(Box.xy, Box.zw, float2(at - 0.9, high)), soft), smoothstep(0.9, 1, at));
    return c;
}

//# Picture wall | Distort | The picture many times, in rows
input float Columns = 3 (1 to 12);
input float Rows = 3 (1 to 12);
input float Gap = 0 (0 to 100);
input float Shift = 0 (0 to 1);
input bool Mirrored = false;
input float Speed = 0 (-2 to 2);

float4 Draw(float2 uv)
{
    float2 many = floor(float2(Columns, Rows) + 0.5), wide = (Box.zw - Box.xy) / Unit, cell = wide / many;
    float2 p = InBox(uv) * many;
    if (any(p < 0) || any(p > many)) return 0;
    p.x += Speed * Time * 0.1 + Shift * fmod(floor(p.y), 2);
    float2 n = floor(p), f = (p - n - 0.5) * cell, room = cell * 0.5 - Gap * 0.5;
    float d = max(abs(f.x) - room.x, abs(f.y) - room.y);
    if (Mirrored) f *= 1 - 2 * abs(fmod(n, 2));
    // Words fit into their place, and a picture fills it.
    float2 fit = max(room, 1) * 2 / wide;
    float scale = Hold < 0.5 ? min(fit.x, fit.y) : max(fit.x, fit.y);
    float4 c = Soft((Box.xy + Box.zw) * 0.5 + f / scale * Unit, 0.8 * max(1 / scale - 1, 0) * 1.1);
    return c * (Gap > 0 ? Cover(d) : 1);
}

//# Ball | Distort | The picture around a ball
input float Radius = 0.9 (0.2 to 2);
input float Speed = 0 (-1 to 1);
input float Shade = 0.6 (0 to 1);
input color Light = #FFFFFF;

float4 Draw(float2 uv)
{
    float2 wide = (Box.zw - Box.xy) / Unit;
    float whole = min(wide.x, wide.y) * 0.5 * Radius;
    float2 p = (uv - (Box.xy + Box.zw) * 0.5) / Unit / whole;
    float r = length(p), z = sqrt(max(1 - r * r, 0));
    [branch] if (r > 1.02) return 0;
    float2 on = float2(atan2(p.x, max(z, 0.0001)), asin(clamp(p.y, -1, 1))) / PI;
    on.x *= Hold < 0.5 ? 1 : min(1, 1.2 * wide.y / wide.x);
    // Where the two sides of a picture meet, they go over into one another.
    float at = frac(on.x + 0.5 + frac(Time * Speed * 0.05));
    if (Hold > 0.5) at = 0.1 + frac(at - 0.0556) * 0.9;
    float soft = max(max(wide.x * 0.5, wide.y) / (PI * whole) / max(z, 0.12) - 1, 0);
    float4 c = Soft(lerp(Box.xy, Box.zw, float2(at, on.y + 0.5)), soft);
    [branch] if (Hold > 0.5 && at > 0.9) c = lerp(c, Soft(lerp(Box.xy, Box.zw, float2(at - 0.9, on.y + 0.5)), soft), smoothstep(0.9, 1, at));
    float3 out_ = float3(p, z);
    float lit = saturate(dot(out_, normalize(float3(-0.5, -0.65, 0.65)))), rim = pow(1 - z, 3) * saturate(dot(p, float2(-0.6, -0.8)));
    c.rgb *= lerp(1, 0.25 + 0.85 * lit, Shade);
    c.rgb = lerp(c.rgb, Light.rgb * c.a, saturate(rim * 1.2 + pow(lit, 40) * 0.35) * Shade);
    return c * Cover((r - 1) * whole);
}

//# Stretch | Distort | From one line on, the picture becomes stripes
input float Position = 0.6 (0 to 1);
input float Angle = 0 (-180 to 180);
input float Strength = 1 (0 to 1);
input float Softness = 40 (1 to 400);

float4 Draw(float2 uv)
{
    float2 way = float2(cos(Angle * PI / 180), sin(Angle * PI / 180)), wide = (Box.zw - Box.xy) / Unit;
    float2 p = (uv - (Box.xy + Box.zw) * 0.5) / Unit;
    float s = dot(p, way) - (Position - 0.5) * dot(abs(way), wide);
    if (s > 0) p -= way * (s - Softness * (1 - exp(-s / Softness))) * Strength;
    return Picture((Box.xy + Box.zw) * 0.5 + p * Unit);
}

//# Swirl | Distort | Water that runs down
input float Angle = 120 (-720 to 720);
input float Radius = 520 (50 to 1200);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 At(float2 uv) { return Picture(Hold < 0.5 ? uv : 1 - abs(1 - frac(uv / 2) * 2)); }

float4 Draw(float2 uv)
{
    float2 center = lerp(Box.xy, Box.zw, float2(CenterX, CenterY)), p = (uv - center) / Unit;
    float t = saturate(1 - length(p) / Radius);
    return At(center + Turn(p, Angle * PI / 180 * t * t) * Unit);
}

//# Flag | Distort | Cloth in the wind, with light on its folds
input float Strength = 26 (0 to 80);
input float Length = 520 (150 to 2000);
input float Speed = 0.5 (0 to 2);
input float Shade = 0.5 (0 to 1);
input float Zoom = 0.9 (0.5 to 1.5);
input bool Pinned = true;

float Rim(float2 q) { float2 w = max(fwidth(q), 0.00001), m = saturate(min(q, 1 - q) / w + 0.5); return m.x * m.y; }

float4 Draw(float2 uv)
{
    float2 center = (Box.xy + Box.zw) * 0.5, p = (uv - center) / Unit / Zoom;
    float t = Time * Speed * 4, k = 2 * PI / Length;
    float a = p.x * k + p.y * k * 0.35 - t, b = p.x * k * 1.7 + p.y * k * 0.8 - t * 1.37 + 1;
    // The side at the pole does not move.
    float free = Pinned ? smoothstep(-0.05, 0.6, InBox(center + p * Unit).x) : 1;
    float high = (sin(a) + 0.4 * sin(b)) * free, slope = (cos(a) + 0.68 * cos(b)) * free;
    p += float2(slope * 0.35, high) * Strength;
    float2 q = center + p * Unit;
    float4 c = PictureEdge(q) * Rim(q);
    float lit = slope * Shade * min(Strength / 26, 1.5) * 0.42;
    c.rgb *= 1 - saturate(-lit);
    return float4(c.rgb + (c.a - c.rgb) * saturate(lit) * 0.6, c.a);
}

//# Wide lens | Distort | Round lines and color edges of a cheap lens
input float Strength = 0.5 (-1 to 1);
input float Fringe = 0.4 (0 to 1);
input float Zoom = 1 (0.5 to 2);

float4 Draw(float2 uv)
{
    float2 center = (Box.xy + Box.zw) * 0.5, p = (uv - center) / Unit, wide = (Box.zw - Box.xy) * 0.5 / Unit;
    float r = dot(p, p) / dot(wide, wide), k = Strength * (Strength < 0 ? 0.3 : 0.8);
    // At the corners the lens shows the corners of the picture, so nothing outside comes in.
    p *= (1 + k * r) / (1 + max(k, 0)) / Zoom;
    float4 sum = 0;
    float3 total = 0;
    for (int i = 0; i < 8; i++)
    {
        float t = i / 7.0;
        float3 w = saturate(1.6 - abs(t - float3(0.1, 0.5, 0.9)) * 4);
        float4 c = Picture(center + p * (1 + (t - 0.5) * Fringe * 0.06 * r) * Unit);
        sum += float4(c.rgb * w, c.a / 8);
        total += w;
    }
    sum.rgb /= total;
    return float4(sum.rgb, max(sum.a, max(sum.r, max(sum.g, sum.b))));
}

//# Reflection | Distort | Stands on a floor that shines
input float Position = 0.72 (0 to 1);
input float Strength = 0.5 (0 to 1);
input float Length = 260 (20 to 1000);
input float Blur = 14 (0 to 60);
input float Ripples = 0.2 (0 to 1);

float4 Draw(float2 uv)
{
    float line_ = lerp(Box.y, Box.w, Position), below = (uv.y - line_) / Unit.y;
    float4 c = Picture(uv);
    float2 q = float2(uv.x, 2 * line_ - uv.y);
    q.x += sin(below * 0.16 / (1 + below * 0.004) - Time * 1.3) * Ripples * min(below * 0.12, 14) * Unit.x;
    float fade = Strength * saturate(1 - below / Length);
    // An object has a room of 100 pixels around it, and the reflection must end in it.
    if (Hold < 0.5) fade *= smoothstep(0, 70, (1 - uv.y) / Unit.y);
    float4 mirror = Soft(q, Blur * saturate(below / 200)) * fade;
    float on = Cover(-below);
    return Hold < 0.5 ? Over(c, mirror * on) : lerp(c, mirror, on);
}

//# Slow camera | Distort | A still picture comes to life, with dust in the light
input float Move = 1 (0 to 3);
input float Speed = 1 (0 to 3);
input float Dust = 0.5 (0 to 1);
input color Tint = #FFF1D6;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 eye = float2(sin(t * 0.21), cos(t * 0.17)) * 22 * Move;
    // The picture is always large enough for the way of the camera.
    float zoom = 1 + (0.055 + 0.03 * sin(t * 0.13)) * Move;
    float4 c = Picture((uv - 0.5) / zoom + 0.5 + eye * Unit);
    // Around words there is no air to fill.
    if (Hold < 0.5) return c;
    float3 light = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        // Near dust is large, soft and fast. Each square of a grid has one grain, which stays inside it.
        float near = 1 + i * 0.9, cell = 210 * near;
        float2 p = (uv / Unit + eye * near * 1.6 + float2(sin(t * 0.1 + i) * 30, t * 7 * near)) / cell + i * 7.3;
        float2 n = floor(p);
        float3 h = Hash3(n + i * 31);
        float size = (3 + 5 * h.z) * near, blur = 1.5 + near * near * 1.4;
        float2 at = 0.3 + 0.4 * h.xy + 0.08 * sin(t * 0.3 + h.yx * 6.28);
        float d = length(p - n - at) * cell;
        light += smoothstep(size + blur, size - blur, d) * (0.35 + 0.65 * h.y) * (0.6 + 0.4 * sin(t * 0.5 + h.x * 6.28)) / near;
    }
    light *= Tint.rgb * Dust * 1.5;
    return float4(c.rgb + light * (c.a - c.rgb), c.a);
}

//# Pixelate | Style | Large pixels
input float Block = 24 (2 to 200);

float4 Draw(float2 uv)
{
    float2 cell = Block * Unit, at = (floor(uv / cell) + 0.5) * cell;
    return (Picture(at) + Picture(at + cell * float2(0.25, 0.25)) + Picture(at + cell * float2(-0.25, 0.25)) + Picture(at + cell * float2(0.25, -0.25)) + Picture(at - cell * 0.25)) / 5;
}

//# Halftone | Style | Dots as in a newspaper
input float Dot = 12 (4 to 60);
input float Angle = 25 (-90 to 90);
input color Ink = #0F172A;
input color Paper = #F8FAFC;
input choice Style = Dots (Dots, Lines, Colors);
input float Contrast = 0 (0 to 1);

float4 Under(float2 p, float angle, float4 here)
{
    // A dot at the edge of a word has its middle in a clear place. It takes the color of the word.
    float4 c = PictureEdge(Turn((floor(p) + 0.5) * Dot, -angle) * Unit);
    c = c.a < 0.5 ? here : c;
    float3 v = c.rgb / max(c.a, 0.001);
    return float4(lerp(v, smoothstep(0.1, 0.9, v), Contrast), 1);
}

float Spot(float2 p, float much)
{
    float r = sqrt(saturate(much)) * 0.72, soft = max(0.06, 0.6 / (Dot * Unit.y * Size.y));
    return smoothstep(r + soft, r - soft, length((p - floor(p)) - 0.5)) * smoothstep(0, 0.02, much);
}

float4 Draw(float2 uv)
{
    float4 here = Picture(uv);
    float2 q = uv / Unit;
    float turn = Angle * PI / 180;
    float2 p = Turn(q, turn) / Dot;
    if (Style < 0.5) return float4(lerp(Paper.rgb, Ink.rgb, Spot(p, 1 - Luma(Under(p, turn, here).rgb))) * here.a, here.a);
    if (Style < 1.5)
    {
        // Along a line the width changes softly.
        float2 a = float2(p.x - 0.5, p.y), b = a + float2(1, 0);
        float dark = 1 - lerp(Luma(Under(a, turn, here).rgb), Luma(Under(b, turn, here).rgb), smoothstep(0, 1, frac(a.x)));
        float w = saturate(dark) * 0.54 - 0.02, soft = max(0.05, 0.6 / (Dot * Unit.y * Size.y));
        return float4(lerp(Paper.rgb, Ink.rgb, smoothstep(w + soft, w - soft, abs(frac(p.y) - 0.5))) * here.a, here.a);
    }
    // The four inks of a printer, each on a grid with its own angle.
    float t1 = turn - 0.61, t2 = turn + 0.44, t3 = turn - 0.87, t4 = turn + 0.0;
    float2 p1 = Turn(q, t1) / Dot, p2 = Turn(q, t2) / Dot, p3 = Turn(q, t3) / Dot;
    float3 v1 = Under(p1, t1, here).rgb, v2 = Under(p2, t2, here).rgb, v3 = Under(p3, t3, here).rgb, v4 = Under(p, t4, here).rgb;
    float k1 = 1 - max(v1.r, max(v1.g, v1.b)), k2 = 1 - max(v2.r, max(v2.g, v2.b)), k3 = 1 - max(v3.r, max(v3.g, v3.b)), k4 = 1 - max(v4.r, max(v4.g, v4.b));
    float3 color = Paper.rgb;
    color *= lerp(1, float3(0.05, 0.68, 0.93), Spot(p1, 1 - v1.r - k1 * 0.6));
    color *= lerp(1, float3(0.93, 0.1, 0.55), Spot(p2, 1 - v2.g - k2 * 0.6));
    color *= lerp(1, float3(1, 0.92, 0.08), Spot(p3, 1 - v3.b - k3 * 0.6));
    color = lerp(color, Ink.rgb, Spot(p, k4 * k4 * 0.9));
    return float4(color * here.a, here.a);
}

//# Letters | Style | The picture made of letters or signs
input choice Signs = Signs (Signs, Letters, Numbers);
input float Height = 20 (10 to 80);
input choice Paint = Picture (Picture, Ink);
input color Ink = #7DD3FC;
input float Shade = 0.8 (0 to 1);

// A sign has 5 rows of 5 dots. One row is a number, and the highest bit is at the left. Each set goes from empty to full.
#define ROWS(a, b, c, d, e) (a * 1048576 + b * 32768 + c * 1024 + d * 32 + e)
static const uint Table[30] =
{
    0, ROWS(0, 0, 0, 0, 4), ROWS(0, 4, 0, 4, 0), ROWS(0, 0, 14, 0, 0), ROWS(0, 14, 0, 14, 0), ROWS(4, 4, 31, 4, 4), ROWS(14, 17, 17, 17, 14), ROWS(14, 21, 23, 16, 14), ROWS(10, 31, 10, 31, 10), ROWS(21, 14, 31, 14, 21),
    0, ROWS(4, 0, 4, 4, 4), ROWS(0, 17, 17, 10, 4), ROWS(31, 4, 4, 4, 4), ROWS(15, 16, 16, 16, 15), ROWS(14, 17, 17, 17, 14), ROWS(17, 25, 21, 19, 17), ROWS(14, 17, 31, 17, 17), ROWS(31, 16, 30, 16, 31), ROWS(30, 17, 30, 17, 30),
    0, ROWS(4, 12, 4, 4, 14), ROWS(31, 1, 2, 4, 4), ROWS(17, 17, 31, 1, 1), ROWS(14, 17, 17, 17, 14), ROWS(30, 1, 14, 1, 30), ROWS(14, 16, 30, 17, 14), ROWS(30, 1, 14, 16, 31), ROWS(31, 16, 30, 1, 30), ROWS(14, 17, 14, 17, 14)
};

float Dotted(uint rows, float2 p)
{
    int2 at = (int2)floor(p);
    if (any(at < 0) || any(at > 4)) return 0;
    return (rows >> (uint)(24 - at.y * 5 - at.x)) & 1;
}

float4 Draw(float2 uv)
{
    float2 cell = float2(Height * 6 / 7, Height), p = uv / Unit / cell, middle = (floor(p) + 0.5) * cell * Unit;
    float4 here = Picture(uv), c = Soft(middle, Height * 0.4);
    float3 v = c.rgb / max(c.a, 0.001);
    float light = saturate(Luma(v));
    uint rows = Table[(uint)(floor(Signs + 0.5) * 10 + min(floor(pow(light, 0.8) * 10), 9))];
    // Four places in the pixel give a smooth edge, also in a small preview.
    float2 q = (p - floor(p)) * float2(6, 7) - float2(0.5, 1), d = float2(6, 7) / (cell * Unit * Size) * 0.25;
    float on = (Dotted(rows, q + d) + Dotted(rows, q - d) + Dotted(rows, q + float2(d.x, -d.y)) + Dotted(rows, q + float2(-d.x, d.y))) / 4;
    // The signs cover only a part of the cell, so they are brighter than the picture.
    float top = max(v.r, max(v.g, v.b));
    float3 ink = Paint < 0.5 ? v * (pow(max(top, 0.001), 0.55) / max(top, 0.001)) : Ink.rgb * (0.35 + 0.65 * light);
    return float4(lerp(here.rgb * (1 - Shade), ink * here.a, on), here.a);
}

//# Chalkboard | Style | A drawing with chalk on a board
input color Board = #20302B;
input color Chalk = #F3F1E7;
input float LineWidth = 2.5 (1 to 10);
input float Lines = 0.6 (0 to 1);
input float Shading = 0.6 (0 to 1);
input float Dust = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float2 d = Unit * LineWidth, p = uv / Unit;
    float a = Luma(PictureEdge(uv - d).rgb), b = Luma(PictureEdge(uv + float2(0, -d.y)).rgb), c = Luma(PictureEdge(uv + float2(d.x, -d.y)).rgb);
    float e = Luma(PictureEdge(uv - float2(d.x, 0)).rgb), f = Luma(PictureEdge(uv + float2(d.x, 0)).rgb);
    float g = Luma(PictureEdge(uv + float2(-d.x, d.y)).rgb), h = Luma(PictureEdge(uv + float2(0, d.y)).rgb), i = Luma(PictureEdge(uv + d).rgb);
    float2 slope = float2(c + 2 * f + i - a - 2 * e - g, g + 2 * h + i - a - 2 * b - c);
    float high = lerp(1.6, 0.12, sqrt(Lines)), edge = Lines > 0 ? smoothstep(high * 0.3, high, length(slope)) : 0;
    float4 here = Picture(uv);
    float light = Luma(here.rgb / max(here.a, 0.001));
    // The side of the chalk leaves long strokes. Bright places get more of them.
    float2 q = Turn(p, 0.75);
    float stroke = Noise(q * float2(0.012, 0.17)) * 0.6 + Noise(q * float2(0.05, 0.45) + 40) * 0.4;
    float tooth = Noise(p * 0.55) * 0.6 + Noise(p * 0.27 + 9) * 0.4;
    float need = 1 - light * light * lerp(0.75, 1.15, Shading);
    float side = smoothstep(need - 0.12, need + 0.3, stroke * 0.75 + tooth * 0.25) * saturate(Shading * 1.6);
    float chalk = max(edge, side * 0.9) * lerp(1, smoothstep(0.12, 0.62, tooth), Dust * 0.85);
    float3 board = Board.rgb * (0.86 + 0.28 * Noise(q * float2(0.003, 0.017))) + Chalk.rgb * 0.05 * Dust * Noise(p * 0.01);
    return float4(saturate(lerp(board, Chalk.rgb, saturate(chalk))) * here.a, here.a);
}

//# Compression | Style | The blocks of a bad video file
input float Strength = 0.5 (0 to 1);
input float Block = 24 (8 to 128);

// The waves of a block with four places on a side, as in a JPEG picture.
static const float4x4 Wave4 = { 0.5, 0.5, 0.5, 0.5, 0.6533, 0.2706, -0.2706, -0.6533, 0.5, -0.5, -0.5, 0.5, 0.2706, -0.6533, 0.6533, -0.2706 };

float4x4 Coarse(float4x4 m, float rough)
{
    m = mul(mul(Wave4, m), transpose(Wave4));
    // Fine waves lose more than wide ones.
    const float4x4 table = { 0.45, 0.6, 1.0, 1.6, 0.6, 0.8, 1.4, 2.0, 1.0, 1.4, 2.0, 2.6, 1.6, 2.0, 2.6, 3.2 };
    float4x4 parts = table * max(rough, 0.001);
    return round(m / parts) * parts;
}

float4 Draw(float2 uv)
{
    float2 cell = Block * Unit, corner = floor(uv / cell) * cell, at = uv / cell - floor(uv / cell);
    float4 s[16], sum = 0;
    [unroll] for (int i = 0; i < 16; i++)
    {
        s[i] = PictureEdge(corner + (float2(i % 4, i / 4) + 0.5) / 4 * cell);
        sum += s[i];
    }
    float3 mean = sum.rgb / max(sum.a, 0.001);
    float4x4 y, cb, cr, a;
    [unroll] for (int k = 0; k < 16; k++)
    {
        // Clear places take the color of the block, so words do not get a dark edge.
        float3 v = s[k].rgb + mean * (1 - s[k].a);
        float l = Luma(v);
        y[k / 4][k % 4] = l;
        cb[k / 4][k % 4] = v.b - l;
        cr[k / 4][k % 4] = v.r - l;
        a[k / 4][k % 4] = s[k].a;
    }
    float rough = Strength * Strength * 0.9 + 0.03;
    float4 h = float4(0.5, cos(PI * at.x * float3(1, 2, 3)) * 0.7071), w = float4(0.5, cos(PI * at.y * float3(1, 2, 3)) * 0.7071);
    float l = dot(w, mul(Coarse(y, rough), h)), blue = dot(w, mul(Coarse(cb, rough * 1.5), h)), red = dot(w, mul(Coarse(cr, rough * 1.5), h));
    float alpha = sum.a > 15.99 ? 1 : saturate(dot(w, mul(Coarse(a, rough * 0.6), h)));
    float3 v = float3(l + red, 0, l + blue);
    v.g = (l - 0.2126 * v.r - 0.0722 * v.b) / 0.7152;
    return lerp(Picture(uv), float4(saturate(v) * alpha, alpha), smoothstep(0, 0.2, Strength));
}

//# Contour lines | Style | Lines of equal brightness, as on a map
input float Levels = 9 (2 to 30);
input float LineWidth = 2.5 (0.5 to 10);
input float Smooth = 10 (2 to 60);
input color Line = #E0F2FE;
input float Fill = 0.35 (0 to 1);

float4 Draw(float2 uv)
{
    float4 here = Picture(uv), c = Soft(uv, Smooth);
    float v = Luma(c.rgb) * floor(Levels), steep = length(float2(ddx(v), ddy(v))) * Unit.y * Size.y;
    // The slope gives the way to the line in pixels. Where the picture is flat there is no line.
    float away = abs(frac(v) - 0.5) / max(steep, 0.0001) - LineWidth * 0.5;
    float on = Cover(away) * smoothstep(0.0008, 0.004, steep);
    float3 flat_ = c.rgb / max(c.a, 0.001) * (floor(v + 0.5) + 0.35) / max(v + 0.35, 0.35);
    return float4(lerp(saturate(flat_) * Fill, Line.rgb, on) * here.a, here.a);
}

//# Dither | Style | A few colors and a pattern of small dots
input choice Pattern = Squares (Squares, Dots, Stipple);
input float Dot = 5 (2 to 24);
input float Levels = 3 (2 to 8);
input choice Paint = Picture (Picture, Colors);
input color Low = #0F172A;
input color High = #FDE68A;

float Order(float2 p) { p = fmod(p, 2); return fmod(2 * p.x + 3 * p.y, 4); }

float4 Draw(float2 uv)
{
    // The other patterns need more room for one dot.
    float dot_ = Pattern < 0.5 ? Dot : Dot * 1.6;
    float2 p = uv / Unit / dot_, id = floor(p);
    float4 here = Picture(uv), c = PictureEdge((id + 0.5) * dot_ * Unit);
    if (c.a < 0.5) c = here;
    float3 v = saturate(c.rgb / max(c.a, 0.001));
    if (Paint > 0.5) v = Luma(v);
    float n = floor(Levels) - 1, need;
    if (Pattern < 0.5) need = (Order(id) * 4 + Order(floor(id / 2)) + 0.5) / 16;
    else if (Pattern < 1.5)
    {
        // Two sets of round dots, one between the other, that grow until they touch.
        float2 q = Turn(uv / Unit / (dot_ * 1.4), PI / 4);
        need = saturate(0.5 - 0.25 * (cos(q.x * PI * 2) + cos(q.y * PI * 2))) * 0.96 + 0.02;
    }
    else
    {
        float2 h = Hash2(id);
        need = clamp(h.x * 0.94 + 0.03 + (dot((p - floor(p)) - 0.5, (p - floor(p)) - 0.5) - 0.12) * 0.7, 0.02, 0.98);
    }
    v = floor(v * n + need) / n;
    v = saturate(v);
    if (Paint > 0.5) v = lerp(Low.rgb, High.rgb, v.r);
    return float4(v * here.a, here.a);
}

//# Engraving | Style | Ink lines as on a bank note
input choice Style = Crossed (Lines, Crossed, Spiral);
input float Spacing = 9 (4 to 40);
input float Angle = 12 (-90 to 90);
input float Relief = 0.6 (0 to 2);
input float Contrast = 1.3 (0.3 to 3);
input color Ink = #1C1917;
input color Paper = #F5EFE0;

float Plate(float phase, float light, float edge)
{
    float need = lerp(-1.02 - edge, 1.02 + edge, saturate(light));
    return smoothstep(need - edge, need + edge, cos(phase));
}

float Across(float2 p, float angle) { float s, c; sincos(angle * PI / 180, s, c); return (p.y * c - p.x * s) / Spacing * PI * 2; }

float4 Draw(float2 uv)
{
    float4 here = Picture(uv), c = Soft(uv, 3);
    if (here.a < 0.99) c = here;
    float light = saturate(0.5 + (Luma(c.rgb / max(c.a, 0.001)) - 0.5) * Contrast);
    float2 p = uv / Unit;
    p += float2(Waves(p / 340), Waves(p / 340 + 7.3)) * 22;
    float edge = clamp(6.2832 / (Spacing * Unit.y * Size.y), 0.02, 1), move = Relief * light * 9.4, ink;
    if (Style > 1.5)
    {
        float2 d = p - lerp(Box.xy, Box.zw, 0.5) / Unit + 0.01;
        ink = Plate(length(d) / Spacing * PI * 2 - atan2(d.y, d.x) + move, light, edge);
    }
    else
    {
        ink = Plate(Across(p, Angle) + move, light, edge);
        if (Style > 0.5)
        {
            ink = max(ink, Plate(Across(p, Angle + 72) * 0.92 + move * 0.7, light / 0.55, edge));
            ink = max(ink, Plate(Across(p, Angle - 38) * 1.13 + move * 0.5, light / 0.28, edge));
        }
    }
    return float4(lerp(Paper.rgb, Ink.rgb, ink) * here.a, here.a);
}

//# Watercolor | Style | Soft brush spots and wet edges
input float Brush = 11 (3 to 18);
input float Edges = 0.5 (0 to 1);
input float Wobble = 0.5 (0 to 1);
input float Grain = 0.4 (0 to 1);
input color Paper = #FBF7EC;

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    float2 at = uv + (float2(Noise(p / 60) + 0.45 * Noise(p / 21), Noise(p / 60 + 37) + 0.45 * Noise(p / 21 + 37)) - 0.72) * 17 * Wobble * Unit;
    float4 here = PictureEdge(at), s[16];
    [unroll] for (int i = 0; i < 16; i++)
    {
        float2 way;
        sincos((i % 8) * PI / 4 + (i < 8 ? 0 : 0.2), way.y, way.x);
        s[i] = PictureEdge(at + way * Brush * (i < 8 ? 0.45 : 1) * Unit);
    }
    // Of four parts around the pixel, the calm ones count. That gives flat spots with a clear edge.
    float4 sum = 0;
    float total = 0, low = 9;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float4 m = here, q = here * here;
        [unroll] for (int j = 0; j < 6; j++)
        {
            float4 v = s[(k * 2 + j % 3) % 8 + (j / 3) * 8];
            m += v;
            q += v * v;
        }
        m /= 7;
        float spread = dot(max(q / 7 - m * m, 0), 1), w = 1 / (0.00002 + spread * spread * 40);
        sum += m * w;
        total += w;
        low = min(low, spread);
    }
    float4 c = lerp(sum / total, here, 0.25);
    float2 slope = float2(Luma(s[0].rgb - s[4].rgb) + s[0].a - s[4].a, Luma(s[2].rgb - s[6].rgb) + s[2].a - s[6].a);
    float3 v = c.rgb / max(c.a, 0.001);
    // Water carries the color to the edge of a spot, and the paper shows through in the middle.
    float pool = Noise(p / 110 + 11), grain = Noise(p * 0.45) * 0.6 + Noise(p * 0.2 + 5) * 0.4;
    float wet = saturate(length(slope) * 1.3 - 0.05) * Edges, thin = (0.1 + 0.3 * pool) * (1 - wet) * Grain;
    v = pow(saturate(v), 1 + wet * 0.8) * (1 - wet * 0.18);
    v = lerp(v, Paper.rgb, thin) * lerp(1, 0.84 + 0.26 * grain, Grain);
    return float4(saturate(v) * c.a, c.a);
}

//# Pixel streaks | Style | Bright parts run down in thin lines
input choice Side = Down (Left, Right, Up, Down);
input float Length = 220 (20 to 800);
input float Threshold = 0.55 (0 to 1);
input float Width = 4 (1 to 30);
input float Amount = 1 (0 to 1);

float4 Draw(float2 uv)
{
    float2 way = Way(Side), p = uv / Unit, side = abs(way.yx);
    float lane = floor(dot(p, side) / Width), along = dot(p, way), part = Length / 20;
    float2 h = Hash2(float2(lane, 3.1));
    // Each lane has its own length. Its steps stand still, so a streak has clean pixels.
    float reach = Length * (0.25 + 0.75 * h.x * h.x), first = (floor(along / part + h.y) - h.y) * part;
    float2 base = side * (lane + 0.5) * Width;
    float4 here = Picture(uv), best = here;
    float most = Luma(here.rgb) + (Luma(here.rgb) > Threshold ? 0.12 : 0);
    [unroll] for (int i = 0; i < 20; i++)
    {
        float at = first - i * part, away = along - at;
        float4 s = PictureEdge((base + way * at) * Unit);
        float l = Luma(s.rgb), score = l - away / reach * 0.45;
        if (l > Threshold && away < reach && score > most) { most = score; best = s * lerp(1, 0.72, away / reach); best.a = s.a; }
    }
    return lerp(here, best, Amount * lerp(Room(uv), 1, here.a));
}

//# Threshold | Style | Only two colors, with a hard edge
input float Cut = 0.5 (0 to 1);
input float Softness = 0.04 (0 to 0.5);
input float Smooth = 2 (0 to 30);
input color Dark = #0B1120;
input color Light = #EEF4FF;
input bool Invert = false;

float4 Draw(float2 uv)
{
    float4 here = Picture(uv), c = Soft(uv, Smooth);
    float l = Luma(c.rgb / max(c.a, 0.001)), on = smoothstep(Cut - Softness * 0.5 - 0.004, Cut + Softness * 0.5 + 0.004, l);
    if (Invert > 0.5) on = 1 - on;
    return float4(lerp(Dark.rgb, Light.rgb, on) * here.a, here.a);
}

//# Grit | Style | Black and white with rough edges
input float Cut = 0.45 (0 to 1);
input float Strength = 0.5 (0 to 1);
input float Grain = 3 (1 to 12);
input float Speed = 6 (0 to 24);
input color Dark = #0A0A0A;
input color Light = #F5F5F4;

float4 Draw(float2 uv)
{
    float4 here = Picture(uv), c = Soft(uv, 4);
    float2 seed = floor(Hash2(float2(floor(fmod(Time * Speed, 4096)), 3)) * 700), p = uv / Unit / Grain;
    float n = Noise(p + seed) * 0.5 + Noise(Turn(p, 0.5) * 0.43 + seed.yx) * 0.3 + Noise(p * 0.11 + 20) * 0.2 - 0.5;
    // Clear places count as dark, so the grain eats the edges of words too.
    float on = smoothstep(-0.03, 0.03, Luma(c.rgb) - Cut + n * Strength * 1.3);
    return float4(lerp(Dark.rgb, Light.rgb, on) * here.a, here.a);
}

//# Thermal camera | Style | The colors of heat, from blue to red
input choice Style = Camera (Camera, Blocks, Bars);
input float Heat = 0.9 (0.2 to 2);
input float Steps = 14 (3 to 40);
input float Block = 20 (6 to 100);
input bool Invert = false;

float3 Colors(float v)
{
    float3 c = float3(0.02, 0.02, 0.04);
    c = lerp(c, float3(0.03, 0.07, 0.47), smoothstep(0, 0.14, v));
    c = lerp(c, float3(0.09, 0.22, 1), smoothstep(0.14, 0.32, v));
    c = lerp(c, float3(0.13, 0.78, 0.95), smoothstep(0.32, 0.5, v));
    c = lerp(c, float3(0.96, 0.98, 1), smoothstep(0.5, 0.6, v));
    c = lerp(c, float3(1, 0.89, 0.3), smoothstep(0.6, 0.7, v));
    c = lerp(c, float3(1, 0.54, 0.1), smoothstep(0.7, 0.84, v));
    return lerp(c, float3(0.95, 0.16, 0.1), smoothstep(0.84, 1, v));
}

float4 Draw(float2 uv)
{
    float2 p = uv / Unit, at = p;
    float gap = 1, soft = 3;
    if (Style > 0.5)
    {
        float2 cell = Style < 1.5 ? float2(Block, Block * 0.6) : float2(Block * 1.4, Block * 0.35), id = floor(p / cell);
        at = (id + 0.5) * cell;
        soft = Block * 0.3;
        float side = abs(frac(p.x / cell.x) - 0.5) * cell.x;
        gap = lerp(0.25, 1, Cover(side - cell.x * 0.44));
        if (Style > 1.5)
        {
            // Each bar reads the picture a little higher or lower, and pulls it long.
            float2 h = Hash2(float2(id.x, 11));
            at.y = (at.y - 540) / (1 + h.x * 0.9) + 540 + (h.y - 0.5) * Block * 5;
        }
    }
    float4 here = Picture(uv), c = Soft(at * Unit, soft);
    if (c.a < 0.5) c = here;
    float v = saturate(Luma(c.rgb / max(c.a, 0.001)));
    if (Invert > 0.5) v = 1 - v;
    v = floor(saturate(v * Heat) * floor(Steps) + 0.5) / floor(Steps);
    return float4(Colors(v) * gap * here.a, here.a);
}

//# Color wheel | Style | Brightness turns into moving colors
input choice Colors = Spectrum (Spectrum, Violet, Ember, Candy);
input float Turns = 0.85 (0.1 to 4);
input float Steps = 0 (0 to 16);
input float Relief = 0.5 (0 to 1);
input float Speed = 0.3 (0 to 2);
input float Amount = 1 (0 to 1);

static const float3 Wheel[28] =
{
    float3(0.05, 0.2, 1), float3(0, 0.85, 1), float3(0.1, 1, 0.25), float3(1, 0.95, 0.1), float3(1, 0.45, 0.05), float3(1, 0.1, 0.75), float3(0.45, 0.1, 1),
    float3(0.01, 0, 0.04), float3(0.06, 0.02, 0.4), float3(0.2, 0.15, 1), float3(0.7, 0.2, 0.95), float3(1, 0.45, 0.75), float3(0.5, 0.95, 1), float3(0.95, 1, 1),
    float3(0, 0, 0), float3(0.2, 0.01, 0.02), float3(0.6, 0.1, 0.04), float3(0.98, 0.41, 0.16), float3(1, 0.7, 0.25), float3(1, 0.9, 0.55), float3(1, 1, 0.92),
    float3(0.02, 0, 0.05), float3(0.3, 0, 0.5), float3(0.75, 0.05, 0.85), float3(1, 0.25, 0.9), float3(0.45, 0.35, 1), float3(0.2, 0.7, 1), float3(0.5, 1, 1)
};

float4 Draw(float2 uv)
{
    float4 here = Picture(uv), c = Soft(uv, 5);
    float light = saturate(Luma(c.rgb / max(c.a, 0.001)));
    float edge = Luma(PictureEdge(uv + Unit * 2.5).rgb) - Luma(PictureEdge(uv - Unit * 2.5).rgb), v = saturate(light + edge * Relief * 0.4);
    if (Steps > 0.99) v = (floor(min(v, 0.999) * floor(Steps)) + 0.5) / floor(Steps);
    float turn = v * Turns + frac(Time * Speed * 0.1);
    // The first wheel goes round. The others go up and come down again.
    float x = Colors < 0.5 ? frac(turn) * 7 : (1 - abs(frac(turn * 0.5) * 2 - 1)) * 6;
    if (Colors > 0.5) x = (1 - abs(frac((v * Turns + 0.12 * sin(frac(Time * Speed * 0.1) * PI * 2)) * 0.5) * 2 - 1)) * 6;
    int i = (int)min(floor(x), 6), set = (int)floor(Colors + 0.5) * 7;
    float3 color = lerp(Wheel[set + i], Wheel[set + (i + 1) % 7], x - i) * (0.25 + 0.75 * pow(max(light, 0.0001), 0.7));
    color = saturate(color + edge * Relief * 0.6);
    return float4(lerp(here.rgb, color * here.a, Amount), here.a);
}

//# Film grain | Texture | Fine moving grain
input float Strength = 0.15 (0 to 1);
input float Grain = 2 (1 to 8);
input float Color = 0 (0 to 1);
input float Shadows = 0 (0 to 1);

float3 Specks(float2 p, float2 seed)
{
    // A soft step between two specks takes away the squares of large grain.
    float2 i = floor(p), f = smoothstep(0.15, 0.85, p - i);
    i += seed;
    return lerp(lerp(Hash3(i), Hash3(i + float2(1, 0)), f.x), lerp(Hash3(i + float2(0, 1)), Hash3(i + 1), f.x), f.y) - 0.5;
}

float4 Draw(float2 uv)
{
    float4 c = Picture(uv);
    float2 seed = floor(Hash2(float2(fmod(floor(fmod(Time, 3600) * 24), 4096), 7)) * 900), p = uv / Unit / Grain;
    float3 n = Specks(p, seed) * 0.85 + Specks(Turn(p, 0.6) * 0.57 + 13, seed + 401) * 0.5;
    n = lerp(n.x, n, Color);
    // With Shadows the light parts stay clean, as on a good film.
    float light = saturate(Luma(c.rgb / max(c.a, 0.001)));
    n *= lerp(1, 1.25 * (1 - light) * (1 - light), Shadows);
    return float4(clamp(c.rgb + n * Strength * c.a, 0, c.a), c.a);
}

//# Paper | Texture | Printed on paper with fibers and folds
input float Strength = 0.5 (0 to 1);
input float Folds = 0.4 (0 to 1);
input float Scale = 1 (0.4 to 3);
input color Tint = #FFF8EA;

float Sheet(float2 p) { return Noise(p * 0.42) * 0.55 + Noise(Turn(p, 0.7) * 0.19) * 0.4; }

float2 Fold(float2 p, float seed)
{
    // Each flat part between the folds has its own slope to the light.
    float3 cell = Cells(p + sin(p.yx * 2.3 + seed) * 0.13 + sin(p.yx * 5.9) * 0.03, seed);
    return float2(cell.z - 0.5, smoothstep(0.09, 0, cell.y - cell.x));
}

float4 Draw(float2 uv)
{
    float2 p = uv / Unit / Scale;
    float h = Sheet(p), light = (Sheet(p + float2(1.6, 1.6)) - h) * 0.9;
    float2 a = Fold(p / 330, 1.3), b = Fold(Turn(p, 0.9) / 150, 4.1);
    float fold = (a.x * 0.3 + b.x * 0.16 + a.y * 0.1 + b.y * 0.06) * Folds;
    float curve = abs(Waves(p / 38 + 3.7)), fiber = smoothstep(0.035, 0.0, curve) * smoothstep(0.52, 0.66, Noise(p / 27 + 80));
    float4 c = Picture(uv + (h - 0.5) * 2 * Strength * Unit + float2(a.x, b.x) * 5 * Folds * Unit);
    float3 v = c.rgb / max(c.a, 0.001);
    // Ink on paper is never full black.
    v = lerp(v, v * 0.93 + 0.05, Strength) * lerp(1, Tint.rgb, saturate(Strength * 1.4));
    v = v * (1 + light * Strength + fold) + fiber * 0.09 * Strength * (0.6 - Luma(v));
    return float4(saturate(v) * c.a, c.a);
}

//# Stone | Texture | Painted on rough stone with veins
input float Strength = 0.6 (0 to 1);
input float Scale = 1 (0.3 to 4);
input float Veins = 0.4 (0 to 1);
input float Color = 0.6 (0 to 1);
input color Tint = #D6CFC4;

float Rock(float2 p) { return Noise(p) * 0.5 + Noise(Turn(p, 0.6) * 2.7 + 3) * 0.3 + Noise(Turn(p, 1.3) * 8 + 8) * 0.15; }

float4 Draw(float2 uv)
{
    float2 p = uv / Unit / 90 / Scale;
    float2 warp = float2(Noise(p * 0.45), Noise(p * 0.45 + 19)) * 0.8;
    float2 q = p + warp;
    float h = Rock(q), e = 0.045;
    float2 slope = float2(Rock(q + float2(e, 0)) - h, Rock(q + float2(0, e)) - h) / e;
    float light = dot(slope, float2(-0.55, -0.8)) * 0.13;
    float vein = pow(saturate(1 - abs(Waves(p * 0.33 + warp * 0.55 + 4)) * 5.5), 5) + 0.6 * pow(saturate(1 - abs(Waves(p * 0.8 + warp * 0.6 + 31)) * 7), 5) * Noise(p * 0.4 + 60);
    float4 c = Picture(uv - slope * 1.1 * Strength * Unit);
    float3 v = c.rgb / max(c.a, 0.001);
    v = lerp(v, lerp(Luma(v) * Tint.rgb * 1.08, v, Color), Strength);
    v *= 1 + (light + (h - 0.5) * 0.4) * Strength * 1.3;
    v = lerp(v, lerp(Tint.rgb * 1.1, v * 0.45, smoothstep(0.35, 0.65, Luma(v)) * 0.8), saturate(vein) * Veins * 0.55);
    return float4(saturate(v) * c.a, c.a);
}

//# Wool | Texture | Knitted with thick wool
input float Stitch = 18 (8 to 80);
input float Depth = 0.7 (0 to 1);
input float Fuzz = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 cell = float2(Stitch, Stitch * 0.8), p = uv / Unit;
    p += (float2(Noise(p / 90), Noise(p / 90 + 9)) - 0.5) * Stitch * 0.35;
    p += (float2(Noise(p * 0.6), Noise(p * 0.6 + 50)) - 0.5) * Stitch * 0.16 * Fuzz;
    // A stitch is a V: two threads that lean to the middle. The row above lies on the row below.
    float2 q = p / cell;
    float column = floor(q.x), x = (q.x - floor(q.x)) - 0.5, side = x < 0 ? -1 : 1;
    float y = q.y + abs(x) * 1.15, row = floor(y), v = (y - floor(y));
    float2 r = Hash2(float2(column * 2 + side, row));
    float across = (abs(x) - 0.25) / 0.25, along = v - 0.5;
    float round_ = saturate(1 - across * across) * saturate(1 - pow(abs(along) * 1.9, 4));
    float high = sqrt(round_), twist = 0.5 + 0.5 * sin((across * 1.6 * side + along * 5.5 + r.x) * 6.2832);
    float2 middle = (float2(column + 0.5 + side * 0.25, row + 0.5 - 0.29) * cell) * Unit;
    float4 here = Picture(uv), c = PictureEdge(middle);
    if (c.a < 0.5) c = here;
    float3 color = c.rgb / max(c.a, 0.001);
    float light = lerp(0.18, 1.08, high) * (0.86 + 0.2 * twist) * (1 + across * side * -0.13) * (0.94 + 0.12 * r.y);
    light *= 1 + (Noise(uv / Unit * float2(0.9, 0.5)) - 0.5) * 0.35 * Fuzz;
    return float4(saturate(color * lerp(1, light, Depth)) * here.a, here.a);
}

//# Cracked glass | Texture | The picture behind broken glass
input float CenterX = 0.62 (0 to 1);
input float CenterY = 0.4 (0 to 1);
input float Shards = 11 (5 to 24);
input float Shift = 9 (0 to 60);
input float LineWidth = 1.6 (0.5 to 8);
input float Strength = 0.6 (0 to 1);

// The middle of a shard. The picture between two middles gets a straight crack.
float2 Middle(float2 c, float n, float k)
{
    float2 h = Hash2(float2(c.x, c.y - n * floor(c.y / n)) + 5) * 0.84 + 0.08, way;
    sincos((c.y + h.y) / k, way.y, way.x);
    return way * max(exp((c.x + h.x) / (k * 0.7)) - 16, 0.5);
}

float4 Draw(float2 uv)
{
    float2 p = (uv - lerp(Box.xy, Box.zw, float2(CenterX, CenterY))) / Unit;
    float r = length(p), n = floor(Shards), k = n / 6.2832;
    // The logarithm of the distance and the angle make a grid with small parts at the hit and large ones far away.
    float2 i = floor(float2(log(r + 16) * k * 0.7, atan2(p.y, p.x + 0.0001) * k)), near = 0, id = 0;
    float best = 1e9;
    [unroll] for (int a = 0; a < 9; a++)
    {
        float2 c = i + float2(a % 3, a / 3) - 1, d = Middle(c, n, k) - p;
        if (dot(d, d) < best) { best = dot(d, d); near = d; id = c; }
    }
    // Only the shards next to this one can have an edge with it.
    float2 own = id;
    id.y -= n * floor(id.y / n);
    float away = 1e4;
    float2 normal = float2(1, 0);
    [unroll] for (int b = 0; b < 9; b++) if (b != 4)
    {
        float2 d = Middle(own + float2(b % 3, b / 3) - 1, n, k) - p, apart = d - near;
        float long_ = length(apart);
        if (long_ > 0.01) { float e = dot((near + d) * 0.5, apart / long_); if (e < away) { away = e; normal = apart / long_; } }
    }
    away = max(away, 0);
    float wide = LineWidth * (0.5 + 0.9 * Hash(id + 3));
    float3 h = Hash3(id + 17);
    // A shard moves a little and bends the light at its edge.
    float bend = exp(-away / 7);
    float2 at = uv + ((h.xy - 0.5) * 2 * Shift + normal * bend * Shift * 0.8) * Unit, split = normal * (0.4 + 2.6 * bend) * min(Shift / 9, 2) * Unit;
    float4 c1 = PictureEdge(at + split), c2 = PictureEdge(at), c3 = PictureEdge(at - split);
    float4 c = float4(c1.r, c2.g, c3.b, max(c2.a, max(c1.a, c3.a)));
    float crack = Cover(away - wide * 0.5), rim = exp(-abs(away - wide * 1.4) / (wide * 0.9)) * saturate(0.5 + 0.7 * dot(normal, float2(-0.6, -0.8)));
    float hit = exp(-r / 26) * Noise(p * 0.45 + 40);
    float shine = (h.z - 0.5) * 0.22 + smoothstep(0.75, 1, h.z) * 0.08;
    float3 v = c.rgb * (1 + shine * Strength) + max(shine, 0) * 0.25 * Strength * c.a;
    v += (c.a - v) * saturate(rim * 0.75 + hit) * Strength;
    v = lerp(v, c.a * 0.06, crack * Strength * 0.75);
    return float4(clamp(v, 0, c.a), c.a);
}

//# Screen lines | Retro | The lines of an old screen
input float Strength = 0.35 (0 to 1);
input float Lines = 4 (2 to 20);

float4 Draw(float2 uv)
{
    float2 p = uv - 0.5;
    float4 c = Picture(0.5 + p * (1 + dot(p, p) * 0.06 * Strength));
    float bar = 0.5 + 0.5 * cos(uv.y / Unit.y / Lines * PI * 2 + Time * 3);
    return float4(c.rgb * (1 - Strength * bar), c.a);
}

//# Data mosh | Retro | Blocks that stick and melt
input float Strength = 0.35 (0 to 1);
input float Block = 60 (16 to 200);
input float Drift = 0.4 (0 to 1);
input float Speed = 0.5 (0 to 2);

float4 Draw(float2 uv)
{
    float4 live = Picture(uv);
    float2 p = uv / Unit, id = floor(p / Block);
    // Some places have blocks of double size, as a video file has.
    float2 wide = floor(p / Block / 2);
    if (Hash(wide + 71.3) < 0.35) id = wide + 500;
    float3 r = Hash3(id);
    // Each block has its own clock, so the whole picture never jumps.
    float round_ = fmod(Time, 7200) * Speed * (0.12 + 0.2 * r.x) + r.y * 40, turn = fmod(floor(round_), 512), at = (round_ - floor(round_));
    float3 now = Hash3(id + turn * 1.7);
    if (now.x > Strength || at > 0.9) return live;
    float2 way = (now.yz - 0.5 + float2(0, 0.25)) * Drift * 220;
    float4 old = Before(uv);
    // Without a frame before it, a block shows the picture from the place where it would come from.
    if (old.a < 0.004) return PictureEdge(uv - way * Unit * at) * (live.a > 0.004 ? 1 : 0);
    // Steps of whole pixels keep the picture sharp. A slow part of the live picture comes through.
    float passed = -log2(max(Kept(1), 0.000001)), ticks = floor(frac(Time / 64) * 960) - floor(frac((Time - passed) / 64) * 960);
    if (ticks < 0) ticks = 1;
    float2 jump = round(way * Unit * Size * min(ticks, 4) / 15) / Size;
    return lerp(live, Before(uv - jump), Kept(4));
}

//# Old film | Retro | Dust, scratches and a picture that shakes
input float Wear = 0.5 (0 to 1);
input float Grain = 0.35 (0 to 1);
input float Shake = 0.4 (0 to 1);
input float Flicker = 0.4 (0 to 1);
input float Age = 0.6 (0 to 1);
input color Tint = #F4DDB0;

// One piece of dust in some squares of a grid: a speck, or a short thread.
float Piece(float2 p, float size, float2 seed, float share)
{
    float2 q = p / size, id = floor(q);
    float3 r = Hash3(id + seed);
    if (r.z > share) return 0;
    float2 h = Hash2(id + seed + 50), d = Turn((q - floor(q)) - 0.3 - 0.4 * r.xy, h.x * 6.2832) * size;
    if (h.y > 0.72) { d.y += sin(d.x * 0.13 + h.x * 9) * 5; return smoothstep(1.7, 0.6, abs(d.y)) * smoothstep(size * 0.2, size * 0.16, abs(d.x)); }
    float wide = 1.5 + 5 * h.y * h.y * h.y * 2.6;
    return smoothstep(wide, wide * 0.55, length(d * float2(1, 1.6)) + (Noise(d * 0.45 + 30) - 0.5) * wide * 0.9);
}

float4 Draw(float2 uv)
{
    float t = fmod(Time, 3600), frame = floor(t * 16);
    float2 seed = floor(Hash2(float2(frame, 5)) * 800);
    // The gate of the projector: a slow swing and a small step with each picture.
    float2 move = float2(sin(t * 1.7) + sin(t * 2.9 + 1), sin(t * 2.3 + 2) + sin(t * 3.7)) * float2(1.1, 2) + (Hash2(float2(frame, 1)) - 0.5) * float2(1, 2.2);
    float4 c = PictureEdge(uv + move * Shake * Unit);
    float3 v = c.rgb / max(c.a, 0.001);
    float2 p = uv / Unit, box = InBox(uv);
    v = lerp(v, Luma(v) * Tint.rgb * 1.06, Age);
    v = lerp(v, v * 0.88 + 0.055 * Tint.rgb, Age);
    v *= 1 - 0.14 * Flicker * (0.75 + 0.45 * sin(t * 3.1) + 0.3 * sin(t * 5.3 + 1));
    float grain = Noise(p * 0.62 + seed) + Noise(Turn(p, 0.8) * 0.4 + seed.yx) - 1;
    v += grain * Grain * 0.3 * (1 - 0.5 * Luma(saturate(v)));
    // Dark dust lies on the film, light dust was on the negative. Some of it stays for a while.
    float share = 0.05 * Wear;
    float dark = Piece(p, 120, seed, share) + 0.7 * Piece(p + 60, 210, floor(t * 0.7) * 3 + 90, share * 2.2), light = Piece(p + 31, 150, seed + 300, share * 0.8);
    // Scratches stand for some seconds and walk slowly to one side.
    float scratch = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float life = t * (0.21 + 0.06 * i) + i * 0.37;
        float3 r = Hash3(float2(fmod(floor(life), 997), i * 7 + 3));
        float x = r.x * 1920 + sin(life * 5 + i) * 7 + sin(p.y * 0.012 + frame * 0.7 + i) * 1.5;
        float seen = step(r.y, 0.25 + 0.75 * Wear) * smoothstep(0.35, 0.6, Noise(float2(p.y * 0.011 - t * 3, i * 9 + 40)));
        scratch += smoothstep(1.5, 0.4, abs(p.x - x)) * seen * (r.z > 0.4 ? 1 : -1) * smoothstep(0, 0.1, (life - floor(life))) * smoothstep(1, 0.9, (life - floor(life)));
    }
    v = lerp(v, 0.04, saturate(dark) * 0.85 * saturate(Wear * 2));
    v = lerp(v, Tint.rgb, saturate(light + max(scratch, 0) * 0.5) * 0.8 * saturate(Wear * 2));
    v *= 1 - saturate(-scratch) * 0.45 * saturate(Wear * 2);
    v *= 1 - smoothstep(0.55, 1.15, length(box - 0.5) * 1.414) * 0.5 * Age;
    return float4(saturate(v) * c.a, c.a);
}

//# VHS tape | Retro | An old video tape that was played too often
input float Wear = 0.5 (0 to 1);
input float Softness = 0.5 (0 to 1);
input float ColorBleed = 0.5 (0 to 1);
input float Jitter = 0.4 (0 to 1);
input float Tracking = 0.35 (0 to 1);
input float Snow = 0.4 (0 to 1);
input float HeadNoise = 0.5 (0 to 1);

float Bright(float3 c) { return dot(c, float3(0.3, 0.59, 0.11)); }
// Noise along one line of the tape. The line cannot change fast, so it is short dashes and not dots.
float2 Dash(float x, float line_) { float i = floor(x), f = x - i; return lerp(Hash2(float2(i, line_)), Hash2(float2(i + 1, line_)), f * f * (3 - 2 * f)) - 0.5; }
// Two soft noises for the color.
float2 Spots(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3 - 2 * f); return lerp(lerp(Hash2(i), Hash2(i + float2(1, 0)), f.x), lerp(Hash2(i + float2(0, 1)), Hash2(i + 1), f.x), f.y) - 0.5; }
float3 Tint(float2 iq) { return iq.x * float3(0.956, -0.272, -1.106) + iq.y * float3(0.621, -0.647, 1.703); }

float4 Draw(float2 uv)
{
    float2 p = uv / Unit, box = InBox(uv);
    // The faults change 15 times in a second. The numbers stay small, because a hash of a large number is not random.
    float t = fmod(Time, 256), tick = floor(t * 15);
    float2 seed = floor(frac(tick * float2(0.7548, 0.5698)) * float2(400, 700));
    float row = floor(p.y / 3);
    float3 h = Hash3(float2(row + seed.y, seed.x));

    // How far this line is moved to the side, in pixels.
    float move = Jitter * 1.4 * ((h.x - 0.5) * 3.4 + sin(p.y * 0.021 + t * 1.3 + 2 * sin(p.y * 0.0071 - t * 0.6)) * 5 + sin(p.y * 0.093 - t * 3.1 + 2 * sin(p.y * 0.037 + t)) * 1.5);
    move -= Wear * 46 * exp(-max(box.y, 0) * 30) * (0.35 + 0.65 * (0.5 + 0.5 * sin(t * 1.1 + sin(t * 0.37) * 3)));
    // The last lines: here the tape goes from one head to the other.
    float edge = 1 - HeadNoise * (0.045 + 0.006 * Hash2(seed).x), heads = smoothstep(edge, edge + 0.003, box.y), down = saturate((box.y - edge) / max(1 - edge, 0.001));
    move += heads * (34 + 90 * down * down + (h.y - 0.5) * 26 + 20 * sin(t * 5 + sin(t * 1.7) * 3));
    // A band where the heads lose the track. It goes up slowly.
    float at = 1.15 - frac((Time - 10) / 11 + 0.2) * 1.5, tall = 0.012 + 0.085 * Tracking;
    float off = (box.y - at) / tall, band = smoothstep(1, 0.35, abs(off + (h.z - 0.5) * 0.5)) * saturate(Tracking * 5);
    // The square keeps the words readable at a low value.
    move += band * Tracking * Tracking * ((h.y - 0.5) * 70 + 95 * sin(off * 2.6 + 0.6));

    float2 q = uv + float2(move * Unit.x, 0);
    // One row of reads: brightness is soft and rings after an edge, and red and blue do not meet.
    float wide = lerp(0.8, 2.9, Softness), total = 0, totalRing = 0;
    float4 sum = 0;
    float3 slope = 0, ring = 0;
    [unroll] for (int i = -5; i <= 2; i++)
    {
        float4 c = PictureEdge(q + float2(i * wide * Unit.x, 0));
        float w = exp(-0.6 * i * i), o = 0.32 * exp(-1.1 * (i + 4.6) * (i + 4.6)) - 0.5 * exp(-0.9 * (i + 2.5) * (i + 2.5));
        sum += c * w; total += w;
        slope += c.rgb * i * w;
        ring += c.rgb * o; totalRing += o;
    }
    sum /= total;
    ring -= sum.rgb * totalRing;
    float3 split = slope / total * float3(1, 0, -1) * ColorBleed * 1.1;

    // Color has much less detail than brightness, and it comes late.
    float late = ColorBleed * (15 + (h.z - 0.5) * 7);
    float4 wash = Soft(q - float2(late * Unit.x, 0), 5 + ColorBleed * 26);
    float3 color = wash.rgb;
    float y = Bright(sum.rgb) + Bright(ring) * (0.35 + 0.5 * Softness);
    color -= Bright(color);
    // Bright parts leave a trail to the right.
    float trail = max(Bright(wash.rgb) - 0.55, 0) * 0.3 * (0.4 + Wear);

    // Where the head has no signal, there is no color.
    float lost = saturate(band * Tracking * 1.2 + heads * 0.7);
    float3 v = y + color * 1.15 * (1 - lost) + split + trail;
    float a = max(sum.a, saturate(max(v.r, max(v.g, v.b))));

    // Noise: fine dashes in the brightness, large soft spots in the color.
    float line_ = row + seed.y, streak = 0;
    float2 dash = Dash(p.x / 4.5 + seed.x, line_), long_ = Dash(p.x / 19 + seed.y, line_ + 900);
    float3 hue = Tint(Spots(float2(p.x / 44, p.y / 8) + seed)) * Snow * 0.17;
    float2 slow = float2(p.x * 0.004, p.y * 0.021 + t * 0.6);
    hue += Tint(float2(sin(slow.y + 2 * sin(slow.x)), sin(slow.y * 0.7 + slow.x + 2.4)) * float2(0.2, 0.12)) * Wear * 0.12;
    float grain = (dash.x * 0.2 + long_.x * 0.12) * Snow * (1.2 - 0.6 * saturate(y));
    // Torn lines: some are full of long white streaks, some keep the picture.
    [branch] if (lost > 0) streak = smoothstep(0.42, 1, (Dash(p.x / (10 + 50 * h.y) + seed.y, line_ + 1700).x + 0.5) * 0.75 + dash.y * 0.35 + (h.x - 0.5) * 0.7) * lost;
    // Places where the tape lost its coat: a bright start and a tail.
    float3 d = Hash3(float2(row + seed.x, seed.y + 211));
    float x = p.x - (d.y * 1.2 - 0.1) * 1080 * Aspect, drop = step(1 - Wear * 0.005 - band * Tracking * 0.05, d.x) * step(0, x) * exp(-max(x, 0) / (25 + 130 * d.z)) * (0.6 + dash.y);

    v += a * (hue + grain + streak + saturate(drop) * 0.9);
    // The black of a tape is not black, and it is cold. The level goes up and down a little.
    v = v * (1 - Wear * (0.13 + 0.03 * sin(t * 1.7))) + a * float3(0.05, 0.055, 0.095) * Wear;
    return float4(clamp(v, 0, a), a);
}

//# Lost sync | Retro | The picture tears, bends and rolls, then stands still
input float Tear = 0.5 (0 to 1);
input float Bend = 0.4 (-1 to 1);
input float Lean = 0.25 (-1 to 1);
input float Roll = 0.3 (0 to 1);
input float Every = 7 (2 to 30);
input float Settle = 1.6 (0.3 to 6);
input bool Always = false;

float Dash(float x, float line_) { float i = floor(x), f = x - i; return lerp(Hash2(float2(i, line_)).x, Hash2(float2(i + 1, line_)).x, f * f * (3 - 2 * f)); }

float4 Draw(float2 uv)
{
    float2 box = InBox(uv), wide = (Box.zw - Box.xy) / Unit;
    // How bad it is now: 1 at the start of a fault, 0 when the picture stands again. A still picture is in the middle of a fault.
    float age = frac((Time - 10) / Every + min(Settle * 0.45 / Every, 0.9)) * Every, bad = smoothstep(1, 0, saturate(age / min(Settle, Every)));
    float roll = Roll * bad * bad;
    if (Always > 0.5) { bad = 0.6; roll = frac(Time * Roll * 0.3); }
    // The room around words does not move. It only goes away for a moment.
    if (any(box != saturate(box))) return Picture(uv) * (1 - saturate(bad * 4));
    float t = fmod(Time, 256), tick = floor(t * 12), row = floor(uv.y / Unit.y / 3);
    float2 seed = floor(frac(tick * float2(0.7548, 0.5698)) * float2(400, 700));
    float h = Hash2(float2(row + seed.y, seed.x)).x - 0.5;

    // The black bar between one picture and the next one.
    float y = box.y + roll, bar = smoothstep(0.462, 0.474, abs(frac(y) - 0.5)) * saturate(roll * 40) * saturate((1 - roll) * 40);
    y = frac(y);
    // Bands of lines that let go. They have new places in each step.
    float pull = 0, noisy = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float3 r = Hash3(seed + float2(i * 7, 3));
        float k = smoothstep(0.02 + 0.08 * r.y, 0, abs(box.y - r.x));
        pull += k * (r.z - 0.4);
        noisy += k;
    }
    float x = box.x + bad * (Tear * (pull * 0.3 + h * (0.006 + 0.03 * noisy)) + Lean * 0.5 * (y - 0.5) * (1 + bad) - Bend * 0.25 * exp(-y * 9));
    // A line that starts too late shows the end of the line before it, after a short black part.
    float gap = 0.06, turn = frac((x + gap * 0.5) / (1 + gap)) * (1 + gap) - gap * 0.5;
    float blank = saturate(1 - max(abs(turn - 0.5) - 0.5, 0) * wide.x / 3);
    float2 at = lerp(Box.xy, Box.zw, float2(saturate(turn), y)), d = float2((1.5 + 9 * noisy * Tear) * bad * Unit.x, 0);
    float4 r = PictureEdge(at + d), g = PictureEdge(at), b = PictureEdge(at - d);
    float4 c = float4(r.r, g.g, b.b, max(g.a, max(r.a, b.a)));
    float snow = (Dash(uv.x / Unit.x / 7 + seed.x, row + seed.y) - 0.45) * Tear * bad * (0.12 + 0.9 * saturate(noisy));
    c.rgb = (c.rgb + snow * c.a) * blank * (1 - bar);
    return float4(clamp(c.rgb, 0, c.a), c.a);
}

//# Snow | Retro | The noise of a weak television signal
input float Amount = 0.4 (0 to 1);
input float Dashes = 6 (2 to 30);
input float Bars = 0.4 (0 to 1);
input float ColorLoss = 0.4 (0 to 1);

float2 Dash(float x, float line_) { float i = floor(x), f = x - i; return lerp(Hash2(float2(i, line_)), Hash2(float2(i + 1, line_)), f * f * (3 - 2 * f)); }

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    float t = fmod(Time, 256), tick = floor(t * 24), row = floor(p.y / 2.5);
    float2 seed = floor(frac(tick * float2(0.7548, 0.5698)) * float2(400, 700));
    float start = Hash2(float2(row, tick)).x * 53;
    float4 c = Picture(uv + float2((Hash2(float2(row + 77, tick)).y - 0.5) * 5 * Amount * Unit.x, 0));
    float2 v = Dash(p.x / Dashes + start + seed.x, row + seed.y);
    float snow = smoothstep(0.2, 0.88, v.x);
    // Now and then a spark.
    float level = snow * snow + 0.6 * smoothstep(0.94, 1, v.y);
    // The noise is not the same from top to bottom, and this moves slowly.
    level *= 1 + Bars * (0.35 * sin(p.y * 0.0074 + t * 0.9) + 0.18 * sin(p.y * 0.029 - t * 1.7));
    float3 rgb = lerp(c.rgb, Luma(c.rgb), ColorLoss * saturate(Amount * 1.6));
    // First the noise lies on the picture. Then it takes the place of the picture.
    rgb += (level - 0.3) * c.a * Amount * 0.6 * (1.1 - 0.5 * saturate(Luma(c.rgb)));
    rgb = lerp(rgb, float3(0.88, 0.93, 1) * level * 0.75 * c.a, smoothstep(0.35, 1, Amount));
    return float4(clamp(rgb, 0, c.a), c.a);
}

//# Ghost | Retro | A weak second picture beside the first
input float Distance = 44 (-300 to 300);
input float Strength = 0.32 (0 to 1);
input float Echoes = 2 (1 to 4);
input float Drift = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = Picture(uv), sum = 0;
    float step_ = Distance * (1 + Drift * 0.25 * sin(fmod(Time, 628.3185) * 0.7)), k = Strength;
    for (int i = 1; i <= 4; i++)
    {
        float w = k * saturate(Echoes - i + 1), at = step_ * i;
        // An echo has less detail than the picture.
        float4 g = (Picture(uv - float2((at - 2.5) * Unit.x, 0)) + Picture(uv - float2((at + 2.5) * Unit.x, 0))) * 0.5, more = g - c;
        // A dark echo is weaker than a bright one, so that the words stay clear.
        sum += (max(more, 0) + min(more, 0) * 0.35) * w;
        k *= Strength * 0.8 + 0.15;
    }
    float a = saturate(max(c.a, c.a + sum.a));
    return float4(clamp(c.rgb + sum.rgb, 0, a), a);
}

//# CRT screen | Retro | Glass, lines and color dots of an old screen
input choice Mask = Slots (Slots, Stripes, Dots, None);
input float Cell = 7 (4 to 40);
input float MaskDepth = 0.6 (0 to 1);
input float Lines = 0.6 (0 to 1);
input float Curve = 0.35 (0 to 1);
input float Glow = 0.45 (0 to 1);
input float Corners = 0.4 (0 to 1);
input float Beam = 0.1 (0 to 1);

float4 Draw(float2 uv)
{
    float2 size = (Box.zw - Box.xy) / Unit, c = InBox(uv) * 2 - 1;
    c += c * c.yx * c.yx * Curve * 0.13;
    float round_ = Curve * 110;
    float2 o = abs(c) * size * 0.5 - size * 0.5 + round_;
    float face = saturate(1 - max(length(max(o, 0)) - round_, 0) / 3);
    float2 p = (c * 0.5 + 0.5) * size;

    // The two lines nearest to this place. A bright line is wider than a dark one.
    float real = Unit.y * Size.y, tall = Cell * 0.6, y = p.y / tall, first = floor(y - 0.5) + 0.5;
    float seen = smoothstep(2.2, 3.4, tall * real), deep = Lines * seen;
    float2 part = c * dot(c, c) * (0.7 + Curve) * Unit;
    float3 light = 0;
    float a = 0;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float far = y - first - i;
        float2 at = Box.xy + float2(p.x, lerp(p.y, (first + i) * tall, seen)) * Unit;
        float4 r = PictureEdge(at + part), g = PictureEdge(at), b = PictureEdge(at - part);
        float3 v = float3(r.r, g.g, b.b);
        v *= v;
        float3 w = lerp(0.27, 0.43, sqrt(v));
        float near = 1 - abs(far);
        light += lerp(v * near, v * exp(-0.5 * far * far / (w * w)) / (w * 2.5066), deep);
        a += max(g.a, max(r.a, b.a)) * near;
    }

    // The mask. Its mean is 1, and it goes away when it is too fine for the real pixels.
    float3 phase = p.x / Cell - float3(0, 1, 2) / 3, cell;
    if (Mask < 0.5 || Mask > 2.5) phase -= 0;
    float shift = floor(p.x / Cell), high = 1;
    if (Mask < 0.5) { float f = abs(frac(p.y / (tall * 2) + 0.5 * fmod(abs(shift), 2)) - 0.5) * 2; high = lerp(1, 1.22 * smoothstep(1, 0.72, f) + 0.02, smoothstep(4, 8, tall * 2 * real)); }
    else if (Mask > 1.5 && Mask < 2.5) { float r = p.y / (Cell * 0.5); phase += 0.5 * fmod(abs(floor(r)), 2); high = 0.55 + 0.9 * sin((r - floor(r)) * PI) * 0.78; }
    float3 lamp = 0.5 + 0.5 * cos(phase * 2 * PI);
    cell = lamp * lamp * 2.667 * high;
    float fine = Mask > 2.5 ? 0 : MaskDepth * smoothstep(3.4, 6, Cell * real);
    light *= lerp(1, cell, fine);

    // Light that spreads in the glass, and the grey of a screen that is on.
    float3 soft = Soft(Box.xy + p * Unit, 14 + 30 * Glow).rgb;
    light = light * (1 + 0.35 * max(fine, deep)) + soft * soft * Glow * 0.55 + a * 0.004;
    // The camera sees where the beam was a moment before.
    float behind = frac(fmod(Time, 1000) * 0.2 + 0.3 - p.y / size.y);
    light *= lerp(1, lerp(0.007, exp(-behind * 5), smoothstep(0, 0.07, behind)) * 3.6 + 0.12, Beam);
    light *= 1 - Corners * 0.55 * saturate(dot(c * c, c * c) * 0.5);
    float3 rgb = sqrt(max(light, 0)) * face;
    a = lerp(Picture(uv).a, saturate(max(a, max(rgb.r, max(rgb.g, rgb.b)))), face);
    return float4(clamp(rgb, 0, a), a);
}

//# Monochrome monitor | Retro | An old computer screen with one color
input choice Phosphor = Green (Green, Amber, White, Blue);
input float Lines = 0.6 (0 to 1);
input float LineSize = 5 (3 to 24);
input float Glow = 0.5 (0 to 1);
input float Curve = 0.3 (0 to 1);
input float Contrast = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float3 color = Phosphor < 0.5 ? float3(0.16, 1, 0.3) : Phosphor < 1.5 ? float3(1, 0.5, 0.06) : Phosphor < 2.5 ? float3(0.8, 0.92, 1) : float3(0.2, 0.52, 1);
    float2 size = (Box.zw - Box.xy) / Unit, c = InBox(uv) * 2 - 1;
    c += c * c.yx * c.yx * Curve * 0.13;
    float round_ = Curve * 110;
    float2 o = abs(c) * size * 0.5 - size * 0.5 + round_, p = (c * 0.5 + 0.5) * size;
    float face = saturate(1 - max(length(max(o, 0)) - round_, 0) / 3);
    float real = Unit.y * Size.y, y = p.y / LineSize, first = floor(y - 0.5) + 0.5, seen = smoothstep(2.2, 3.4, LineSize * real);
    float light = 0, a = 0;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float far = y - first - i, near = 1 - abs(far);
        float2 at = Box.xy + float2(p.x, lerp(p.y, (first + i) * LineSize, seen)) * Unit;
        // The trace is a little soft along the line.
        float4 s = (PictureEdge(at - float2(1.3 * Unit.x, 0)) + PictureEdge(at + float2(1.3 * Unit.x, 0))) * 0.5;
        float v = saturate(Luma(s.rgb));
        v = lerp(v * v, v * v * v * 1.5, Contrast);
        float w = lerp(0.25, 0.42, sqrt(v));
        light += lerp(v * near, v * exp(-0.5 * far * far / (w * w)) / (w * 2.5066), Lines * seen);
        a += s.a * near;
    }
    float soft = Luma(Soft(Box.xy + p * Unit, 12 + 40 * Glow).rgb);
    float dim = 1 - 0.4 * saturate(dot(c * c, c * c) * 0.5);
    light *= 1.05 * dim;
    // The strongest light goes to white.
    float3 rgb = color * (light + soft * soft * Glow * 0.45 * dim + a * 0.006) + light * light * 0.3;
    rgb = sqrt(max(rgb, 0)) * face;
    a = lerp(Picture(uv).a, saturate(max(a, max(rgb.r, max(rgb.g, rgb.b)))), face);
    return float4(clamp(rgb, 0, a), a);
}

//# Wall of screens | Retro | The picture on a wall of old monitors
input float Across = 4 (1 to 8);
input float Down = 3 (1 to 8);
input bool OnePicture = false;
input float Gap = 0.12 (0.02 to 0.4);
input float Swell = 0.4 (0 to 1);
input float Spill = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 count = floor(float2(Across, Down) + 0.5), p = InBox(uv) * count, id = clamp(floor(p), 0, count - 1), size = (Box.zw - Box.xy) / Unit / count;
    float2 q = (p - id) * 2 - 1, half_ = size * 0.5 - Gap * 0.5 * min(size.x, size.y);
    float round_ = half_.y * 0.16;
    if (any(p != clamp(p, 0, count))) return 0;
    float2 at = q * size * 0.5, o = abs(at) - half_ + round_;
    float far = length(max(o, 0)) + min(max(o.x, o.y), 0) - round_;
    float2 g = at / half_;
    // The glass is round: the middle of the picture is larger.
    g *= 1 - Swell * 0.3 + Swell * 0.15 * dot(g, g);
    float2 place = saturate(g * 0.5 + 0.5);
    if (OnePicture > 0.5) place = (id + place) / count;
    place = lerp(Box.xy, Box.zw, place);
    // A small picture of a large one: the blur is as large as one pixel of the small picture.
    float less = OnePicture > 0.5 ? 1 : max(count.x, count.y);
    float4 c = Soft(place, less * 0.55), wash = Soft(place, 60);
    // No two monitors are the same, and a soft bar goes down each of them.
    float3 h = Hash3(id + 3);
    float t = fmod(Time, 1000), bar = frac(p.y - id.y - t * (0.11 + 0.06 * h.x) + h.y);
    float3 rgb = c.rgb * lerp(1, float3(0.88, 1, 1.1), (h.z - 0.3) * 0.7) * (0.86 + 0.22 * h.x + 0.13 * smoothstep(0, 0.1, bar) * smoothstep(0.5, 0.1, bar));
    rgb *= 0.55 + 0.45 * smoothstep(0, half_.y * 0.22, -far);
    rgb += c.a * 0.05 * smoothstep(0.35, 0, length(g - float2(-0.45, -0.6)));
    float inside = Cover(far), out_ = max(far, 0) / max(half_.y, 1);
    // The case of the monitor, with the light of the glass on it.
    float3 box = c.a * float3(0.022, 0.024, 0.03) * (1.3 - 0.5 * q.y) + wash.rgb * Spill * exp(-out_ * 9) * 0.55;
    box *= smoothstep(0, 2.5, min(size.x * (1 - abs(q.x)), size.y * (1 - abs(q.y))) * 0.5) * 0.8 + 0.2;
    rgb = lerp(box, rgb, inside);
    return float4(clamp(rgb, 0, c.a), c.a);
}

//# Degauss | Retro | The picture swims in false colors, and then it is clear
input float Strength = 0.5 (0 to 1);
input float Every = 8 (3 to 60);
input float Settle = 2.4 (0.5 to 8);

float4 Draw(float2 uv)
{
    // A still picture is in the middle of it.
    float age = frac((Time - 10) / Every + min(Settle * 0.35 / Every, 0.9)) * Every, k = saturate(1 - age / min(Settle, Every));
    // It starts in a sixth of a second and not at once, so it is not a flash.
    k *= k * smoothstep(0, 0.17, age);
    float2 box = InBox(uv), c = box - 0.5;
    float swing = age * 13, amount = Strength * k;
    float2 move = float2(sin(c.y * 9 + swing), cos(c.x * 8 + swing * 0.83)) * (0.35 + length(c)) * amount * 60 * Unit;
    float2 part = float2(1, 0.3) * amount * (4 + 22 * length(c)) * Unit * cos(swing * 0.5);
    float4 r = Picture(uv + move + part), g = Picture(uv + move), b = Picture(uv + move - part);
    float a = max(g.a, max(r.a, b.a));
    // The magnet moves the light to dots of another color.
    float place = sin(box.x * 4.1 + age * 1.1) + sin(box.y * 5.3 - age * 1.7) + sin((box.x + box.y) * 3.1 + age * 0.7);
    float3 tint = 0.5 + 0.5 * cos(2 * PI * (place * 0.33 + float3(0, 0.33, 0.67)));
    float3 rgb = float3(r.r, g.g, b.b);
    rgb = lerp(rgb, (rgb * 0.75 + Luma(rgb) * 0.25) * tint * 1.7, saturate(amount * 1.5));
    return float4(clamp(rgb, 0, a), a);
}

//# Digital glitch | Retro | Blocks and bands jump, in short bursts
input float Amount = 0.5 (0 to 1);
input float Every = 4 (1 to 20);
input float Length = 0.8 (0.2 to 3);
input float Block = 90 (20 to 300);
input float ColorSplit = 0.5 (0 to 1);
input bool Always = false;

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    // Between two bursts the picture is calm. A still picture is in a burst.
    float turn = (Time - 10) / Every + min(Length * 0.45 / Every, 0.45), age = frac(turn) * Every, on = Always > 0.5 ? 0.75 : step(age, Length) * (0.45 + 0.55 * sin(PI * saturate(age / Length)));
    float t = fmod(Time, 256), k = Amount * on;
    // Places change ten times in a second. Parts that change the light change only two times in a second.
    float quick = floor(t * 10), slow = floor(t * 2);
    float2 seed = floor(frac(quick * float2(0.7548, 0.5698)) * float2(400, 700)), calm = floor(frac(slow * float2(0.7548, 0.5698)) * float2(400, 700));
    float move = 0, split = ColorSplit * 5 * k, lines_ = 0, noisy = 0, hold = -1;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float tall = i == 0 ? Block * 1.3 : Block * 0.3, band = floor(p.y / tall + Hash2(seed + i).x * 5);
        float3 r = Hash3(float2(band + seed.y, seed.x + i * 31));
        if (r.x < k * (i == 0 ? 0.6 : 0.34))
        {
            move += (r.y - 0.5) * (i == 0 ? 420 : 170) * k;
            split += (r.z > 0.45 && r.z < 0.75) ? ColorSplit * 60 * k : 0;
        }
        float3 s = Hash3(float2(floor(p.y / tall + Hash2(calm + i).y * 5) + calm.y, calm.x + i * 47));
        if (s.x < k * 0.16) { if (s.y < 0.4) lines_ = 1; else if (s.y < 0.65) noisy = 1; else if (s.y < 0.85) hold = s.z; }
    }
    // Some blocks show another part of the picture.
    float2 cell = floor(p / Block / float2(1.7, 1)), h = Hash2(cell + seed);
    float2 jump = h.x < k * 0.14 ? (Hash2(cell + seed.yx + 9) - 0.5) * float2(520, 220) * k : 0;
    float2 q = uv + (float2(move, 0) + jump) * Unit;
    // Some bands show one column of the picture, pulled out to a line.
    if (hold >= 0) q.x = min(q.x, lerp(Box.x, Box.z, 0.25 + 0.6 * hold));
    float2 d = float2(split * Unit.x, 0);
    float4 r = Picture(q + d), g = Picture(q), b = Picture(q - d);
    float a = max(g.a, max(r.a, b.a));
    float3 rgb = float3(r.r, g.g, b.b);
    float dash = Hash2(float2(floor(p.x / 9) + seed.x, floor(p.y / 4) + seed.y)).x;
    rgb = lerp(rgb, a * (0.08 + 0.3 * dash) * float3(0.75, 0.9, 1), noisy * 0.75);
    rgb *= 1 - lines_ * 0.6 * step(0.5, frac(p.y / 8));
    return float4(clamp(rgb, 0, a), a);
}

//# Color lock bands | Retro | Bands of the picture in one color only
input float Amount = 0.45 (0 to 1);
input float Strength = 0.65 (0 to 1);
input float Bands = 7 (2 to 24);
input float Speed = 0.6 (0 to 2);

// The color of a band, and in w how much of it there is, in one step of the time.
float4 Band(float y, float step_)
{
    float2 seed = floor(frac(step_ * float2(0.7548, 0.5698) + 0.31) * float2(400, 700));
    float3 r = Hash3(float2(floor(y * Bands + seed.x * 0.013) + seed.y, seed.x));
    float3 k = r.y < 0.25 ? float3(1, 0.13, 0.2) : r.y < 0.5 ? float3(0.14, 0.95, 0.42) : r.y < 0.75 ? float3(0.18, 0.34, 1) : float3(1, 0.2, 0.86);
    return float4(k, step(r.x, Amount));
}

float4 Draw(float2 uv)
{
    float2 box = InBox(uv), p = uv / Unit;
    float t = fmod(Time * Speed, 512), now = floor(t), y = box.y - (((p.y / 3) - floor(p.y / 3)) - 0.5) * 3 * Unit.y / max(Box.w - Box.y, 0.001);
    // A new pattern comes in softly.
    float4 a = Band(y, now), b = Band(y, now + 1), k = lerp(float4(a.rgb * a.w, a.w), float4(b.rgb * b.w, b.w), smoothstep(0.75, 1, (t - floor(t))));
    float2 d = float2(5 * k.w * Strength * Unit.x, 0);
    float4 c = Picture(uv), l = Picture(uv + d), r = Picture(uv - d);
    float light = Luma(c.rgb), row = floor(p.y / 3), full = max(c.a, max(l.a, r.a));
    float3 rgb = float3(lerp(c.r, l.r, k.w), c.g, lerp(c.b, r.b, k.w));
    // The color is in the middle tones. White stays bright, so that words can be read.
    float3 one = k.rgb / max(k.w, 0.001) * (0.07 * full + 1.15 * light) + pow(saturate(light), 3) * 0.55;
    rgb = lerp(rgb, one, k.w * Strength);
    // A few thin lines of one color.
    float3 h = Hash3(float2(row, now + 7));
    float thin = step(h.x, Amount * 0.035) * smoothstep(0, 0.02, box.x - h.y) * smoothstep(0.5, 0.1, box.x - h.y) * Strength;
    rgb += thin * full * 0.55 * (h.z < 0.33 ? float3(1, 0.1, 0.1) : h.z < 0.66 ? float3(0.1, 1, 0.2) : float3(0.15, 0.25, 1));
    return float4(clamp(rgb, 0, full), full);
}

//# Raster lines | Retro | The picture as a landscape of bright lines
input float Spacing = 12 (6 to 40);
input float Push = 55 (0 to 120);
input float Width = 1.8 (0.8 to 6);
input float KeepColor = 0.6 (0 to 1);
input color Light = #CFE8FF;
input float Glow = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    float real = Unit.y * Size.y, gap = max(Spacing, 2.6 / max(real, 0.01)), first = floor(p.y / gap), wide = max(Width, 0.8 / max(real, 0.01));
    // A line can go up by nine spaces. More would need more reads.
    float push = min(Push, gap * 9);
    // A picture stands on black. Words stand on nothing.
    float solid = min(PictureEdge(lerp(Box.xy, Box.zw, 0.06)).a, PictureEdge(lerp(Box.xy, Box.zw, 0.94)).a);
    float3 sum = 0;
    [loop] for (int i = 0; i < 11; i++)
    {
        float y = (first + i + 0.5) * gap - gap;
        float2 at = float2(uv.x, y * Unit.y);
        float4 a = Picture(at - float2(4 * Unit.x, 0)), b = Picture(at + float2(4 * Unit.x, 0));
        float la = Luma(a.rgb), lb = Luma(b.rgb), l = (la + lb) * 0.5;
        // On a steep part the line is nearer than it looks from above.
        float slope = (lb - la) * push / 8, far = abs(p.y - (y - l * push)) / sqrt(1 + slope * slope);
        float3 color = lerp(Light.rgb * l, (a.rgb + b.rgb) * 0.5, KeepColor);
        sum += (color * 1.15 + Light.rgb * 0.0225 * (a.a + b.a)) * (saturate((wide - far) * real + 0.5) + Glow * 0.4 * exp(-far * far / (wide * wide * 9)));
    }
    float a = max(solid, saturate(max(sum.r, max(sum.g, sum.b))));
    return float4(clamp(sum, 0, a), a);
}

//# Overdriven video | Retro | Two strong colors, bright edges and comets
input color Ground = #1B2F8F;
input color Subject = #E8306A;
input color Edges = #FFE9D0;
input float Overload = 0.5 (0 to 1);
input float Comets = 0.4 (0 to 1);
input float Lines = 0.4 (0 to 1);
input float Amount = 0.9 (0 to 1);

float4 Draw(float2 uv)
{
    float2 p = uv / Unit;
    float4 c = Picture(uv), near = Soft(uv - float2(3 * Unit.x, 0), 5), far = Soft(uv - float2(10 * Unit.x, 0), 40);
    float a = max(c.a, 0.001), l = Luma(c.rgb) / a, s = Luma(near.rgb) / max(near.a, 0.05), w = Luma(far.rgb) / max(far.a, 0.05);
    // The processor cuts the picture in two at the brightness around each place.
    float level = lerp(0.45, w, 0.45), cut = smoothstep(-0.1, 0.1, lerp(l, s, 0.5) - level);
    float3 rgb = lerp(Ground.rgb * (0.25 + 1.1 * s), Subject.rgb * (0.45 + 0.75 * s), cut);
    // Light runs over at the edges and in the brightest parts.
    float edge = saturate(abs(l - w) * 2.2 - 0.25) * Overload, hot = smoothstep(0.72, 1, l);
    rgb = lerp(rgb, Edges.rgb, saturate(edge * 0.8 + hot * 0.9));
    float real = Unit.y * Size.y;
    rgb *= 1 - Lines * 0.5 * (0.5 + 0.5 * cos(p.y / 7 * 2 * PI)) * smoothstep(2.6, 4.5, 7 * real);
    // Comets: places where the tape gave no signal, with a long tail.
    float t = fmod(Time, 256), row = floor(p.y / 6);
    [unroll] for (int i = 0; i < 2; i++)
    {
        float tick = floor(t * 8 + i * 0.5);
        float3 h = Hash3(float2(row + i * 300, tick));
        float x = p.x - (h.y * 1.2 - 0.1) * 1080 * Aspect, round_ = 1 - pow(abs(((p.y / 6) - floor(p.y / 6)) * 2 - 1), 2);
        rgb += step(h.x, Comets * 0.022) * step(0, x) * exp(-max(x, 0) / (30 + 150 * h.z)) * round_ * Edges.rgb;
    }
    return float4(saturate(lerp(c.rgb / a, rgb, Amount)) * c.a, c.a);
}
