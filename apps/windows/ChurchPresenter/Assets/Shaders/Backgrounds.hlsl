// The backgrounds of the app. A new library starts with Aurora, Light rays, Bokeh and Waves. A line "//# Name | Category | note" starts each one.

//# Aurora | Light and motion | Slow curtains of light
input float Speed = 0.35 (0 to 2);
input float Height = 0.55 (0 to 1);
input color Low = #2DD4BF;
input color High = #7C3AED;
input color Sky = #050A18;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = float2(uv.x * Aspect, uv.y);
    float3 c = Sky.rgb * (1.3 - 0.6 * uv.y);
    for (int i = 0; i < 3; i++)
    {
        float shift = i * 3.7;
        float bend = Fbm(float2(p.x * (1.1 + i * 0.4) + shift + t * 0.12, t * 0.10 + shift));
        float base = lerp(0.95, 0.35, Height) + (bend - 0.5) * 0.7 + i * 0.07;
        float up = base - uv.y;
        float rays = 0.55 + 0.45 * Noise(float2(p.x * (14 + i * 6) + bend * 9 + t * 0.4, t * 0.25 + shift));
        float light = smoothstep(-0.05, 0.03, up) * exp(-max(up, 0) * (3.6 - i * 0.5)) * rays;
        c += lerp(Low.rgb, High.rgb, saturate(up * 2.2 + i * 0.18)) * light * (0.62 - i * 0.12);
    }
    c += (Hash(uv * Size + frac(Time)) - 0.5) / 128;
    return float4(saturate(c), 1);
}

//# Light rays | Light and motion | Soft rays from above
input float Speed = 0.4 (0 to 2);
input float Rays = 0.6 (0 to 1);
input float SourceX = 0.3 (0 to 1);
input color Light = #FBBF24;
input color Shade = #1E3A8A;

float4 Draw(float2 uv)
{
    float2 from = float2((SourceX - uv.x) * Aspect, -0.25 - uv.y);
    float angle = atan2(from.x, -from.y), far = length(from), t = Time * Speed;
    float a = Noise(float2(angle * 9 + t * 0.35, t * 0.12)), b = Noise(float2(angle * 23 - t * 0.5, 4 + t * 0.17));
    float beam = pow(saturate(a * 0.65 + b * 0.45), 2.2) * exp(-far * 0.9) * 3.2;
    float glow = exp(-far * 1.9) * 1.6;
    float3 c = Shade.rgb * (0.55 - 0.35 * uv.y) + Light.rgb * (glow + beam * Rays);
    float2 d = float2(uv.x * Aspect, uv.y) * 26 + float2(t * 0.35, t * 0.8);
    float dust = smoothstep(0.10, 0.0, length((d - floor(d)) - 0.2 - 0.6 * float2(Hash(floor(d)), Hash(floor(d) + 7.3)))) * step(0.82, Hash(floor(d) + 3.1));
    c += Light.rgb * dust * beam * 0.8;
    c += (Hash(uv * Size + frac(Time)) - 0.5) / 128;
    return float4(saturate(c), 1);
}

//# Bokeh | Light and motion | Drifting out-of-focus lights
input float Speed = 0.3 (0 to 2);
input float Amount = 0.55 (0 to 1);
input float LightSize = 0.5 (0.1 to 1);
input color Warm = #F59E0B;
input color Cool = #3B82F6;
input color Back = #0A0F1F;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float3 c = Back.rgb * (1.25 - 0.5 * length(uv - 0.5));
    for (int layer = 0; layer < 3; layer++)
    {
        float scale = 2.2 + layer * 1.5;
        float2 p = float2(uv.x * Aspect, uv.y) * scale + float2(t * (0.10 + layer * 0.05), t * (0.16 + layer * 0.06)) + layer * 17.3;
        // A light can reach into the cells beside its own.
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                float2 cell = floor(p) + float2(x, y);
                float who = Hash(cell + layer * 5.1);
                // Most lights are off or do not reach this pixel. Their color costs nothing.
                [branch] if (who < 1 - Amount) continue;
                float2 at = cell + 0.5 + 0.35 * float2(sin(t * 0.5 + who * 6.3), cos(t * 0.4 + who * 9.1));
                float radius = (0.22 + 0.55 * Hash(cell + 2.7)) * (0.4 + LightSize);
                float d = length(p - at) / radius;
                [branch] if (d >= 1) continue;
                float disc = smoothstep(1, 0.86, d) * (0.45 + 0.55 * smoothstep(0.55, 0.95, d));
                float pulse = 0.6 + 0.4 * sin(t * 1.3 + who * 40);
                c += lerp(Warm.rgb, Cool.rgb, step(0.5, Hash(cell + 9.4))) * disc * pulse * (0.34 - layer * 0.08);
            }
    }
    return float4(saturate(c), 1);
}

//# Waves | Light and motion | Calm lines along the lower third
input float Speed = 0.35 (0 to 2);
input float Swell = 0.5 (0 to 1);
input float Level = 0.62 (0 to 1);
input color Line = #22D3EE;
input color Deep = #4338CA;
input color Back = #060A1A;

float4 Draw(float2 uv)
{
    float t = Time * Speed, x = uv.x * Aspect;
    float3 c = lerp(Back.rgb, Deep.rgb * 0.35, uv.y * uv.y);
    for (int i = 0; i < 7; i++)
    {
        float k = i / 6.0;
        float y = Level + k * 0.26 + Swell * 0.10 * (sin(x * (1.6 + k) + t * (0.9 + k * 0.5) + i * 1.3) + 0.5 * sin(x * (3.4 - k) - t * 0.7 + i * 2.1));
        float d = uv.y - y;
        float3 tone = lerp(Line.rgb, Deep.rgb, k);
        c += tone * smoothstep(0.0028, 0, abs(d)) * (0.75 - 0.45 * k);
        c += tone * exp(-abs(d) * 34) * 0.16;
        c += tone * smoothstep(0, 0.35, d) * 0.05;
    }
    c += (Hash(uv * Size + frac(Time)) - 0.5) / 128;
    return float4(saturate(c), 1);
}

//# Light beam | Light and motion | One beam of light with dust in it
input float Angle = -28 (-90 to 90);
input float Place = 0.42 (0 to 1);
input float Width = 90 (5 to 400);
input float Speed = 0.4 (0 to 2);
input color Inside = #BFE3FF;
input color Outside = #2563EB;
input color Back = #070B1C;

float4 Draw(float2 uv)
{
    float2 p = (uv - float2(0.5, Place)) / Unit, q = Turn(p, radians(-Angle));
    float t = Time * Speed, along = q.x / 1080;
    float wide = Width * (1 + 0.45 * along) * (1 + 0.10 * sin(t * 0.7));
    wide = max(wide, 2);
    float d = abs(q.y), core = exp(-d * d / (wide * wide * 0.10)), body = exp(-d / wide * 1.5), halo = exp(-d / (wide * 4.5));
    float mist = 0.72 + 0.45 * Waves(float2(along * 1.4 - frac(t * 0.05 / 64) * 64 + 90, q.y / 260 + 7));
    float fade = smoothstep(-1.5, -0.2, along + 0.25) * 0.35 + 0.65;
    float3 c = Back.rgb * (1.15 - 0.4 * uv.y) + Outside.rgb * (halo * 0.22 + body * 0.42 * mist) * fade;
    c += Inside.rgb * core * 0.42 * mist * fade;
    for (int i = 0; i < 2; i++)
    {
        float2 g = q / (52 + i * 34) + float2(frac(t * (0.16 - i * 0.05) / 64) * 64, 0) + 80, cell = floor(g);
        cell.x = fmod(cell.x, 64);
        float2 h = Hash2(cell + i * 31), at = 0.5 + 0.3 * float2(sin(t * 0.4 + h.x * 40), cos(t * 0.33 + h.y * 40));
        float dust = exp(-dot((g - floor(g)) - at, (g - floor(g)) - at) * (900 + 900 * h.x)) * step(0.55, h.y);
        c += Inside.rgb * dust * (body + halo * 0.15) * (0.55 + 0.45 * sin(t * 1.1 + h.x * 30)) * 0.9;
    }
    return float4(saturate(Unband(c, uv)), 1);
}

//# Falling light | Light and motion | Thin streaks that fall like quiet rain
input float Spacing = 46 (12 to 200);
input float Trail = 0.55 (0.1 to 1);
input float LineWidth = 3 (1 to 40);
input float Speed = 0.5 (0 to 2);
input choice Direction = Down (Left, Right, Up, Down);
input color Lines = #93C5FD;
input color Back = #0A1024;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, m = uv - 0.5;
    // From here y is the way that the streaks fall.
    p = Direction < 0.5 ? float2(p.y, -p.x) : Direction < 1.5 ? p.yx : Direction < 2.5 ? float2(p.x, -p.y) : p;
    float t = Time * Speed;
    float3 c = Back.rgb * (1.3 - 1.4 * dot(m, m));
    for (int i = 0; i < 3; i++)
    {
        float far = 1 - i * 0.27, x = p.x / (Spacing * far) + i * 0.37 + 300, column = floor(x), h = Hash(float2(column, i * 13 + 5)), h2 = Hash(float2(i * 7 + 3, column));
        float period = 1500 * far, y = frac(p.y / period + h - frac(t * (0.05 + 0.05 * h2) * (1 - i * 0.2)));
        // y goes from 0 at the end of the way up to 1 at the head.
        float body = saturate((y - 1 + Trail * 0.6) / (Trail * 0.6)), head = (1 - y) * period;
        float w = LineWidth * far, d = abs((x - floor(x)) - 0.5) * Spacing * far;
        float tip = head < w * 0.5 ? length(float2(d, w * 0.5 - head)) : d;
        float line_ = Cover(tip - w * 0.5) - Cover(tip + w * 0.5);
        float side = saturate(1 - abs((x - floor(x)) - 0.5) * 2);
        // The glow goes around the head, and it ends before the next column.
        float under = y * period, glow = under < period * 0.5 ? exp(-length(float2(d, under)) / (7 * far + w)) : body * exp(-length(float2(d, max(head - 8, 0) * 0.22)) / (7 * far + w));
        glow *= side * side * (3 - 2 * side);
        c += Lines.rgb * (line_ * body * body * 0.55 + glow * 0.26) * (1 - i * 0.28) * step(0.38, h2);
    }
    return float4(saturate(Unband(c, uv)), 1);
}

//# Floating dust | Light and motion | Tiny lights that drift and twinkle
input float Amount = 0.5 (0 to 1);
input float DotSize = 5 (1 to 30);
input float Angle = 70 (0 to 360);
input float Speed = 0.4 (0 to 2);
input color Dust = #FFE2B0;
input color Glow = #7A4A2B;
input color Back = #0F0B14;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, m = uv - 0.5;
    float t = Time * Speed;
    float2 way = float2(cos(radians(Angle)), -sin(radians(Angle)));
    float light = saturate(0.5 + 0.8 * Waves(p / 900 + 2 * float2(cos(t * 0.06), sin(t * 0.06)) + 4));
    float3 c = Back.rgb * 1.1 + Glow.rgb * (0.10 + 0.42 * light * light) * (1 - 1.1 * dot(m, m));
    for (int i = 0; i < 3; i++)
    {
        float grid = 54 + i * 42, near = 0.5 + i * 0.4;
        // The field starts again after 64 cells, and a dot never leaves its cell.
        float2 q = p / grid - frac(way * t * (0.10 + 0.03 * i) / 64) * 64, cell = floor(q), f = q - cell - 0.5;
        cell -= 64 * floor(cell / 64);
        float2 h = Hash2(cell + i * 71 + 3);
        float3 turn = sin(t * float3(0.3 + 0.3 * h.y, 0.25 + 0.3 * h.x, 0.8 + h.x) + h.xyy * 50);
        f -= 0.30 * turn.xy;
        float d = length(f) * grid, r = DotSize * 0.75 * near * (0.6 + 0.8 * h.x), pixels = r * Unit.y * Size.y;
        // Large dots have a soft halo that ends before the side of the cell.
        float spot = saturate(1 - d / max(r, 1 / (Unit.y * Size.y))), halo = saturate(1 - d / min(r * 4, grid * 0.2));
        c += Dust.rgb * (spot * spot * 1.3 * min(1, pixels * pixels) + halo * halo * 0.13) * (0.55 + 0.45 * turn.z) * step(1 - Amount, frac(h.x * 3.7 + h.y * 5.1)) * (0.45 + 0.55 * light);
    }
    return float4(saturate(Unband(c, uv)), 1);
}

//# Ripples | Light and motion | Rings on still water around one point
input float Spacing = 120 (30 to 400);
input float Strength = 0.5 (0 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Light = #9BD8F0;
input color Water = #0F3D56;

float4 Draw(float2 uv)
{
    float2 p = (uv - float2(CenterX, CenterY)) / Unit, m = uv - 0.5;
    float t = Time * Speed, r = length(p);
    float2 out_ = p / max(r, 0.001);
    // A little noise in the distance makes the rings look like water and not like a target.
    float bent = r + 14 * Waves(p / 330 + 4 + float2(sin(t * 0.11), cos(t * 0.13)));
    float phase = (bent / Spacing - frac(t * 0.25)) * 2 * PI;
    float fade = exp(-r / 620) * smoothstep(0, Spacing * 0.7, r);
    float slope = (cos(phase) + 0.35 * cos(phase * 2 + 1.1)) * fade * Strength;
    float side = dot(out_, normalize(float2(-0.5, -0.86)));
    float shine = pow(saturate(slope * (0.35 + 0.65 * abs(side)) * 1.1), 2.5);
    float3 c = Water.rgb * (0.95 - 0.45 * uv.y - 0.5 * dot(m, m) + slope * (0.30 + 0.25 * side));
    c += Light.rgb * (shine * 0.40 + 0.10 * exp(-r / 420));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Soft wave | Light and motion | One wide ribbon of light across the picture
input float Place = 0.6 (0 to 1);
input float Height = 0.5 (0 to 1);
input float Width = 260 (20 to 700);
input float Speed = 0.5 (0 to 2);
input color Bright = #F0ABFC;
input color Body = #6D28D9;
input color Back = #0C0820;

// The time is made small before a place is added to it. A large sum would lose the fine steps, and lines would get rough.
float Phase(float x) { return fmod(x, 6.2831853); }
float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.5, x = (uv.x - 0.5) * Aspect;
    float tall = Height * 0.24;
    float top = Place + tall * (sin(x * 1.9 + Phase(t)) + 0.35 * sin(x * 3.7 - Phase(t * 0.8) + 1));
    float slope = tall * (1.9 * cos(x * 1.9 + Phase(t)) + 1.295 * cos(x * 3.7 - Phase(t * 0.8) + 1));
    // The ribbon turns, so its lower side comes near and goes away.
    float wide = Width / 1080 * (0.78 + 0.22 * sin(x * 1.3 - Phase(t * 0.7) + 0.5));
    float d = (uv.y - top) / sqrt(1 + slope * slope), k = d / max(wide, 0.01);
    float body = smoothstep(-0.015, 0.03, d) * exp(-max(k, 0) * max(k, 0) * 1.3) * (0.62 + 0.38 * exp(-max(k, 0) * 5));
    float rim = exp(-abs(d) * 75) * 0.5 + exp(-abs(d) * 14) * 0.22;
    float silk = 0.8 + 0.2 * sin(k * 9 + x * 2.2 + Phase(t));
    float2 m = uv - 0.5;
    float3 c = Back.rgb * (1.4 - 1.2 * dot(m, m)) + Body.rgb * body * silk * 0.72 + lerp(Body.rgb, Bright.rgb, 0.75) * rim * (0.65 + 0.35 * sin(x * 1.1 + Phase(t * 0.6)));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Strands | Light and motion | Many fine threads of light that twist
input float Threads = 16 (4 to 20);
input float Spread = 0.5 (0 to 1);
input float LineWidth = 2 (1 to 20);
input float Speed = 0.5 (0 to 2);
input color First = #38BDF8;
input color Second = #A855F7;
input color Back = #080B1A;

// The time is made small before a place is added to it. A large sum would lose the fine steps, and lines would get rough.
float Phase(float x) { return fmod(x, 6.2831853); }
float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.6, x = (uv.x - 0.5) * Aspect, y = uv.y - 0.5, count = floor(Threads + 0.5);
    float2 m = uv - 0.5;
    float3 c = Back.rgb * (1.4 - 1.3 * dot(m, m));
    float slow = x * 1.15 + Phase(t * 0.4), tall = (0.10 + 0.26 * Spread) * (0.80 + 0.30 * sin(slow)), grow = (0.10 + 0.26 * Spread) * 0.345 * cos(slow);
    float each = 2.6 / max(count - 1, 1), mixed = 0.25 * sin(x * 1.5 + Phase(t * 0.5)), a = x * 1.6 + Phase(t) - 0.3, b = x * 2.7 - Phase(t * 0.7) - 1.21;
    // All threads have the same two waves. A small turn from one to the next makes the twist, and it needs no new sine.
    float2 one, two, turn1, turn2;
    sincos(a, one.x, one.y);
    sincos(b, two.x, two.y);
    sincos(each, turn1.x, turn1.y);
    sincos(each * 1.7, turn2.x, turn2.y);
    float2 light = 0;
    float next = 1 / max(count - 1, 1), pixels = Unit.y * Size.y, full = min(LineWidth * pixels, 1), reach = LineWidth * pixels * 0.5 + 0.5;
    // Far above and below the threads there is no light, and no work.
    [branch] if (abs(y) < tall + 0.13) [loop] for (int i = 0; i < 20; i++)
    {
        if (i >= count) break;
        float k = i * next;
        float wave = 0.62 * one.x + 0.38 * two.x, at = tall * wave, slope = tall * (0.992 * one.y + 1.026 * two.y) + grow * wave;
        float d = abs(y - at) * 1080 * rsqrt(1 + slope * slope);
        float line_ = clamp(reach - d * pixels, 0, full), glow = saturate(1 - d * d * 0.00012);
        light += float2(1, saturate(k + mixed)) * (line_ * 0.36 + glow * glow * glow * 0.045) * (0.4 + 2.4 * k * (1 - k));
        one = float2(one.x * turn1.y + one.y * turn1.x, one.y * turn1.y - one.x * turn1.x);
        two = float2(two.x * turn2.y + two.y * turn2.x, two.y * turn2.y - two.x * turn2.x);
    }
    c += First.rgb * (light.x - light.y) + Second.rgb * light.y;
    return float4(saturate(Unband(c, uv)), 1);
}

//# Sound waves | Light and motion | Bars that move like music, without sound
input choice Look = Bars (Bars, Dots, Line, Hills);
input float Count = 48 (8 to 120);
input float Height = 0.5 (0.05 to 1);
input float Place = 0.5 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color First = #3B5BFF;
input color Second = #E04BC4;
input color Back = #0B0B1C;

// The time is made small before a place is added to it. A large sum would lose the fine steps, and lines would get rough.
float Phase(float x) { return fmod(x, 6.2831853); }
float Signal(float x, float t)
{
    float s = 0.34 * sin(x * 9.1 + Phase(t * 1.3)) + 0.27 * sin(x * 17.3 - Phase(t * 1.9) + 1) + 0.22 * sin(x * 31.7 + Phase(t * 2.3) + 2) + 0.17 * sin(x * 53.9 - Phase(t * 2.9) + 4);
    return s * (0.22 + 0.78 * exp(-(x - 0.5) * (x - 0.5) * 9));
}
float Level(float x, float t)
{
    float loud = 0.22 + 0.78 * exp(-(x - 0.5) * (x - 0.5) * 9), up = 0.5 + 0.5 * Signal(x, t) / loud;
    return saturate(0.06 + 1.1 * loud * up * up);
}
float4 Draw(float2 uv)
{
    float t = Time * Speed, wide = Aspect * 1080, y = (uv.y - Place) * 1080, tall = Height * 540, count = floor(Count + 0.5), cell = wide / count;
    float column = (floor(uv.x * count) + 0.5) / count, side = (uv.x - column) * wide, on = 0, glow = 0;
    if (Look < 1.5)
    {
        float high = tall * Level(column, t), r = cell * 0.29;
        float2 q = Look < 0.5 ? float2(side, max(abs(y) - max(high - r, 0), 0)) : float2(side, y - floor(y / cell + 0.5) * cell);
        on = Cover(length(q) - r);
        if (Look > 0.5) on *= 1 - smoothstep(high - cell * 0.5, high + cell * 0.5, abs(floor(y / cell + 0.5) * cell));
        glow = exp(-max(abs(y) - tall * Level(uv.x, t), 0) / 90);
    }
    else if (Look < 2.5)
    {
        float at = Signal(uv.x, t) * tall, slope = (Signal(uv.x + 0.001, t) - Signal(uv.x - 0.001, t)) * tall / (0.002 * wide);
        float d = abs(y - at) / sqrt(1 + slope * slope);
        on = Cover(d - 2.5);
        glow = exp(-d / 40);
    }
    else
    {
        float high = tall * Level(uv.x, t);
        on = saturate(0.5 + (high - abs(y)) / 40) * (0.35 + 0.65 * saturate(abs(y) / max(high, 1)));
        glow = exp(-max(abs(y) - high, 0) / 90);
    }
    float2 m = uv - 0.5;
    float3 tone = lerp(First.rgb, Second.rgb, uv.x), c = Back.rgb * (1.3 - 1.2 * dot(m, m)) + tone * glow * 0.12;
    c = lerp(c, tone, on * 0.52);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Sea of dots | Light and motion | A wide field of points that rolls like water
input float Swell = 0.5 (0 to 1);
input float DotSize = 6 (1 to 20);
input float Horizon = 0.4 (0 to 0.8);
input float Speed = 0.5 (0 to 2);
input color Near = #67E8F9;
input color Far = #6366F1;
input color Back = #070A18;

// The time is made small before a place is added to it. A large sum would lose the fine steps, and lines would get rough.
float Phase(float x) { return fmod(x, 6.2831853); }
float Rise(float x, float z) { return 0.55 * sin(x * 1.7 + z * 1.1 + Phase(Time * Speed * 0.6)) + 0.45 * sin(x * 0.9 - z * 2.3 + Phase(Time * Speed * 0.45) + 1); }
float Ground(float x, float z) { return 0.6 - Rise(x, z) * 0.28 * Swell / (0.6 + z); }
float4 Draw(float2 uv)
{
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - Horizon), m = uv - 0.5;
    float3 c = Back.rgb * (1.3 - 0.8 * dot(m, m)) + Far.rgb * 0.24 * exp(-abs(p.y - 0.09) * 9 * saturate(abs(p.y - 0.09) * 8 + 0.25));
    float pixel = 1 / (Unit.y * Size.y), z = 0.6 / max(p.y, 0.02);
    // The waves are low, so a few steps find how far the water is at this place. Then only the nearest rows of dots matter.
    z = Ground(p.x * z, z) / max(p.y, 0.02);
    z = Ground(p.x * z, z) / max(p.y, 0.02);
    float row = floor(z / 0.085);
    for (int i = 0; i < 2; i++)
    {
        float far = max((row + i) * 0.085, 0.1), x = (floor(p.x * far / 0.058) + 0.5) * 0.058, high = Rise(x, far);
        float2 d = (float2(x, 0.6 - high * 0.28 * Swell / (0.6 + far)) / far - p) * 1080;
        float r = DotSize * (0.9 + 0.4 * high) / far;
        // A dot that is smaller than a pixel gets weaker, not larger.
        float spot = saturate((max(r, pixel) - length(d)) / pixel + 0.5) * min(1, r * r / (pixel * pixel)), k = saturate((far - 0.9) / 5);
        c += lerp(Near.rgb, Far.rgb, k) * spot * (0.20 + 0.50 * saturate(0.5 + 0.5 * high)) * (1 - k * k) * step(0.02, p.y);
    }
    return float4(saturate(Unband(c, uv)), 1);
}

//# Flock of birds | Light and motion | Birds that turn together in the evening sky
input float Amount = 0.6 (0.1 to 1);
input float BirdSize = 16 (5 to 40);
input float Speed = 0.5 (0 to 2);
input color Sky = #1D2B4F;
input color Evening = #C9785A;
input color Birds = #0A0E1C;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5);
    float low = saturate(uv.y * 1.1 - 0.05);
    float3 c = lerp(Sky.rgb * 1.05, lerp(Sky.rgb, Evening.rgb, 0.8) * 0.86, low * sqrt(low));
    c *= 1 + 0.16 * Waves(float2(p.x * 0.9 + sin(t * 0.02) * 2, p.y * 4) + 6);
    float2 mid = float2(0.52 * sin(t * 0.13 + 0.4), -0.14 + 0.13 * sin(t * 0.19 + 1)), q = p - mid;
    // The flock is one cloud that stretches and bends.
    q = Turn(q, 0.5 * sin(t * 0.11));
    q.y += 0.12 * sin(q.x * 3.2 + t * 0.31);
    float full = 1.1 - length(q / float2(0.66 + 0.12 * sin(t * 0.17), 0.20 + 0.05 * sin(t * 0.23 + 2))) + 0.5 * Waves(q * 4 + float2(sin(t * 0.13), cos(t * 0.17)) + 3);
    full *= 1.5 * Amount;
    float dark = 0;
    // Most of the sky has no birds and needs no work.
    [branch] if (full > 0.05) for (int i = 0; i < 3; i++)
    {
        float grid = (25 + i * 7) * max(1, BirdSize / 18), small = 0.62 + 0.17 * i;
        float2 g = Turn(q, i * 0.8 + 0.3) * 1080 / grid + 100 + i * 13, cell = floor(g), h = Hash2(cell + i * 37);
        float3 move = sin(t * float3(0.5 + h.y, 0.4 + h.x, 7) + h.xyx * 40);
        float2 f = (g - cell - 0.5 - 0.24 * move.xy) * grid;
        // Back to the picture, so that all birds stay upright.
        f = Turn(f, -(i * 0.8 + 0.3));
        float r = BirdSize * 0.5 * small * (0.75 + 0.5 * h.y), flap = 0.55 * move.z + 0.15;
        float2 w = float2(abs(f.x), f.y), tip = float2(r, -flap * r);
        float d = length(w - tip * saturate(dot(w, tip) / dot(tip, tip))), thick = r * 0.42 * saturate(1.15 - w.x / r);
        dark = max(dark, saturate(0.5 + (thick * 0.5 - d) * Unit.y * Size.y) * min(1, r * Unit.y * Size.y * 0.4) * step(1 - full, h.x * 0.9 + 0.05));
    }
    c = lerp(c, Birds.rgb, dark * 0.85);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Blocks | Light and motion | Square blocks that rise and sink in low light
input float CellSize = 96 (40 to 300);
input float Depth = 0.6 (0 to 1);
input float Angle = 225 (0 to 360);
input float Speed = 0.5 (0 to 2);
input color High = #6E9BD8;
input color Low = #1B2748;

float Rise(float2 cell)
{
    float h = Hash(cell + 200);
    float2 w = sin(Time * Speed * float2(0.5, 0.25 + 0.3 * h) + float2(cell.x * 0.45 + cell.y * 0.25, h * 6.2832));
    return 0.5 + 0.26 * w.x + 0.24 * w.y;
}
float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit / CellSize, cell = floor(p), f = p - cell - 0.5, m = uv - 0.5;
    float2 way = float2(cos(radians(Angle)), sin(radians(Angle)));
    float high = Rise(cell), shade = 0;
    // Walk to the light from cell to cell. A higher block on the way puts this place in its shadow.
    float2 go = float2(way.x < 0 ? -1 : 1, way.y < 0 ? -1 : 1), each = 1 / max(abs(way), 0.0001), next = (0.5 - f * go) * each, at = cell;
    for (int i = 0; i < 3; i++)
    {
        float far = min(next.x, next.y);
        float2 onto = next.x < next.y ? float2(1, 0) : float2(0, 1);
        at += onto * go;
        next += onto * each;
        shade = max(shade, saturate((Rise(at) - high - far * 0.42 / max(Depth, 0.05)) * 6 / (1 + far * 2)));
    }
    float2 e = abs(f) - 0.5 + 0.09, side = max(e, 0);
    float d = (length(side) + min(max(e.x, e.y), 0) - 0.06) * CellSize;
    // The rim of a block is round, so the side to the light is bright.
    float2 out_ = side / max(length(side), 0.0001) * sign(f);
    float rim = saturate(length(side) / 0.06) * dot(out_, way);
    float3 c = lerp(Low.rgb, High.rgb, saturate(high * high * 0.85));
    c *= 0.72 + 0.30 * rim + 0.10 * dot(f, way);
    c *= 1 - 0.62 * shade;
    c = lerp(Low.rgb * 0.28, c, Cover(d));
    c *= 0.98 - 0.8 * dot(m, m);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Water | Light and motion | Clear water with a moving net of light
input float NetSize = 330 (80 to 900);
input float Light = 0.5 (0 to 1);
input float Swell = 0.5 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Shallow = #1E8FA8;
input color Deep = #0B2F57;

// The time is made small before a place is added to it. A large sum would lose the fine steps, and lines would get rough.
float2 Phase(float2 x) { return fmod(x, 6.2831853); }
// Three waves of light together make a net of six-sided cells. The bends before it hide that they are equal.
float Net(float2 q, float t)
{
    q += 0.55 * sin(q.yx * float2(0.83, 0.71) + Phase(float2(t, -0.8 * t)) + 1);
    q += 0.34 * sin(q.yx * float2(1.7, 1.9) + Phase(float2(-1.1 * t, 0.9 * t)));
    float3 w = cos(float3(q.x, dot(q, float2(-0.5, 0.866)), dot(q, float2(-0.5, -0.866))) * 2);
    float k = saturate((3 - w.x - w.y - w.z) / 4.5);
    k *= k; k *= k;
    return k * k * 0.5 + k * k * k * k * 0.5;
}
float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = (uv - 0.5) / Unit / NetSize, m = uv - 0.5;
    // The slope of a few long waves bends all that is seen through the water.
    float2 one = Phase(t * float2(0.5, 0.43)), two = Phase(t * float2(-0.7, 0.6));
    float2 slope = cos(float2(p.x * 1.3 + p.y * 0.7, p.y * 1.7 - p.x * 0.6) + one) + 0.6 * cos(float2(p.x * 2.9 - p.y * 1.7, p.y * 3.1 + p.x * 1.9) + two);
    float2 q = p + slope * 0.24 * Swell;
    q *= 3.6;
    float a = Net(q, t * 0.5), b = Net(Turn(q, 0.9) * 1.55 + 7, t * 0.6);
    float net = a * 0.7 + b * 0.35 + a * b * 0.8;
    float shine = pow(saturate(0.5 + 0.28 * (slope.x * 0.6 - slope.y * 0.8)), 6);
    float3 c = lerp(Shallow.rgb, Deep.rgb, saturate(uv.y * 0.75 + 0.10 + 0.22 * Waves(p * 0.5 + 6) + 0.25 * dot(m, m)));
    c *= 0.66 + 0.10 * (slope.x + slope.y) * Swell;
    c += (Shallow.rgb * 0.75 + 0.20) * net * Light * 0.85 + shine * 0.10 * Swell;
    c *= 1 - 0.5 * dot(m, m);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Gradient | Soft color | Three colors in a line, circle, fan or diamond
input choice Form = Line (Line, Circle, Fan, Diamond);
input float Angle = 60 (0 to 360);
input float Spread = 1 (0.3 to 2);
input float Speed = 0.5 (0 to 2);
input color First = #0B1026;
input color Middle = #3B2A78;
input color Last = #A8456E;

float4 Draw(float2 uv)
{
    float t = Time * Speed, a = radians(Angle) + 0.18 * sin(t * 0.21), k;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5);
    if (Form < 0.5)
    {
        float2 way = float2(cos(a), sin(a));
        float far = 0.5 * (abs(way.x) * Aspect + abs(way.y));
        k = 0.5 + 0.5 * (dot(p, way) / far + 0.12 * sin(t * 0.33)) / Spread;
    }
    else
    {
        p -= 0.12 * float2(sin(t * 0.27), cos(t * 0.19));
        float corner = 0.5 * length(float2(Aspect, 1));
        float2 q = Turn(p, -a);
        if (Form < 1.5) k = (sqrt(dot(p, p) + 0.03) - 0.14) / corner / Spread;
        // The soft middle takes away the hard point of a fan.
        else if (Form < 2.5) k = 0.5 - 0.5 * q.x / sqrt(dot(q, q) + 0.05 * Spread * Spread);
        else k = (sqrt(q.x * q.x + 0.002) + sqrt(q.y * q.y + 0.002)) / corner / 1.2 / Spread;
    }
    return float4(Unband(Mix3(saturate(k), First.rgb, Middle.rgb, Last.rgb), uv), 1);
}

//# Silk | Soft color | Liquid bands of color with soft and sharp folds
input float Speed = 0.5 (0 to 2);
input float Folds = 0.6 (0 to 1);
input float PatternSize = 1 (0.5 to 2);
input color Deep = #0A0618;
input color First = #43208F;
input color Second = #A63A66;
input color Third = #C76A3C;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) * 1.15 / PatternSize;
    float2 spin = Spin(t * 0.18);
    p = Turn(p, 0.5 + Folds * (0.5 * sin(p.x * 1.9 + t * 0.12) + 0.6 * sin(p.y * 2.7 - t * 0.09 + 1)));
    float2 n = float2(Flow(p * 1.5 + 5.2, spin), Flow(p * 1.5 + 11.7, spin));
    float2 q = p + Folds * 0.55 * n;
    float a = Flow(q * float2(0.8, 2.1) + 21.3, spin), b = Flow(q * float2(0.6, 1.5) + 33.9, spin) - 0.1;
    float hard = pow(saturate(n.x * 0.6 + 0.5), 1.5), wide = lerp(0.6, 0.1, hard);
    float x = smoothstep(-wide, wide, a), y = smoothstep(-wide, wide, b);
    float3 c0 = Deep.rgb * Deep.rgb, c1 = First.rgb * First.rgb, c2 = Second.rgb * Second.rgb, c3 = Third.rgb * Third.rgb;
    float3 c = sqrt(lerp(lerp(c0, c1, x), lerp(c1 * 0.6, lerp(c2, c3, smoothstep(0.1, 0.9, n.y + 0.4)), x), y));
    float fold = max(1 - abs(2 * x - 1), 1 - abs(2 * y - 1)) * hard;
    // Fine waves of light along the bands make it look like cloth and not like paint.
    float thread = sin((a + 0.6 * b) * 16 + n.x * 3);
    c *= (0.86 + 0.16 * n.y + 0.10 * thread * Folds) * (1 + 0.35 * fold);
    return float4(Unband(c, uv), 1);
}

//# Mesh gradient | Soft color | Big soft patches of color that drift
input float Speed = 0.5 (0 to 2);
input float Softness = 0.6 (0 to 1);
input float Swirl = 0.3 (0 to 1);
input color First = #101A4D;
input color Second = #5B2A9D;
input color Third = #0E6E83;
input color Fourth = #96416C;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.22;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5);
    p = Turn(p, 2.2 * Swirl * smoothstep(0, 1.1, length(p)));
    float2 spin = Spin(t * 0.8);
    p += 0.22 * float2(Flow(p * 1.3 + 7.1, spin), Flow(p * 1.3 + 15.9, spin));
    float narrow = lerp(20, 5, Softness), sum = 0;
    float3 c = 0;
    float2 wide = float2(Aspect * 0.42, 0.42);
    // Eight points: each color has two, so that no color fills one side of the picture.
    [unroll] for (int i = 0; i < 8; i++)
    {
        float2 at = float2(i % 4 / 1.5 - 1, i < 4 ? -0.8 : 0.8) + 0.55 * float2(sin(t * (0.9 + 0.13 * i) + i * 2.4), cos(t * (0.7 + 0.11 * i) + i * 1.7));
        float2 d = p - at * wide;
        // The small number is for a place far from all points.
        float w = exp(-dot(d, d) * narrow) + 0.0005;
        int k = i < 4 ? i : (i + 2) % 4;
        float3 one = k == 0 ? First.rgb : k == 1 ? Second.rgb : k == 2 ? Third.rgb : Fourth.rgb;
        c += one * one * w;
        sum += w;
    }
    return float4(Unband(sqrt(c / sum), uv), 1);
}

//# Plasma | Soft color | Glowing gas that folds into itself
input float Speed = 0.5 (0 to 2);
input float PatternSize = 1 (0.4 to 2.5);
input float Glow = 0.5 (0 to 1);
input color Light = #B072E8;
input color Gas = #4A1D96;
input color Back = #07040F;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.22;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) * 1.7 / PatternSize;
    float2 spin = Spin(t);
    float2 w = float2(Flow(p + 3.7, spin), Flow(p + 19.1, spin));
    float2 q = p + 0.8 * w;
    float a = Flow(q * 1.2 + 31.3, spin), b = Flow(q * 2.3 + w.yx + 47.7, spin);
    float n = a + 0.35 * b, thread = 1 - smoothstep(0, lerp(0.35, 0.8, Glow), abs(n));
    float cloud = smoothstep(-0.7, 0.8, w.x + 0.5 * b);
    float3 c = Back.rgb + Gas.rgb * (0.25 + 0.75 * thread) * (0.35 + 0.75 * cloud);
    c = lerp(c, Light.rgb, thread * thread * thread * cloud * lerp(0.35, 0.95, Glow));
    return float4(Unband(c, uv), 1);
}

//# Swirl | Soft color | Two colors that turn slowly around each other
input float Speed = 0.5 (0 to 2);
input float Detail = 1 (0.3 to 3);
input float Balance = 0.45 (0 to 1);
input color First = #1C4796;
input color Second = #A04E72;
input color Shade = #0A0D24;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.5, n = 0, k = 1.7 * Detail, a = 1;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5);
    // Two slow whirls, then waves where each round bends the place for the next, finer one.
    float2 one = float2(0.42 + 0.06 * sin(t * 0.2), -0.12), two = float2(-0.45, 0.16 + 0.06 * cos(t * 0.17)), d = p - one;
    p = one + Turn(d, 2.6 * exp(-dot(d, d) * 5));
    d = p - two;
    p = two + Turn(d, -2.9 * exp(-dot(d, d) * 5));
    [unroll] for (int i = 0; i < 3; i++)
    {
        float2 s = float2(sin(p.y * k * 1.7 + t * 0.8 + i * 1.9), cos(p.x * k * 1.4 - t * 0.6 + i * 2.7));
        p += s * 0.4 / k;
        n += a * sin(dot(p, float2(1.1, i % 2 ? -1.0 : 0.9)) * k + t * (0.4 - 0.1 * i));
        k *= 1.55;
        a *= 0.62;
    }
    n = n / 2 * 0.5 + 0.5;
    float x = smoothstep(0.15, 0.85, n + (Balance - 0.5) * 0.7);
    float3 c = sqrt(lerp(First.rgb * First.rgb, Second.rgb * Second.rgb, x));
    // The line where the colors meet is dark. It gives the picture depth.
    float meet = 1 - abs(2 * x - 1);
    c = lerp(c, Shade.rgb, 0.05 + 0.4 * meet * meet + 0.25 * length(uv - 0.5));
    return float4(Unband(c, uv), 1);
}

//# Satin | Soft color | A cloth with soft folds that moves in the air
input float Speed = 0.5 (0 to 2);
input float Folds = 7 (2 to 16);
input float Depth = 0.6 (0 to 1);
input float Shine = 0.45 (0 to 1);
input float Angle = 12 (-90 to 90);
input color Cloth = #7A1F38;
input color Highlight = #E79AA8;

// The height of the cloth, and its slope in yz. One look is enough, because each step also takes its slope along.
float3 Height(float2 p, float t)
{
    float2 s, c;
    float k = Folds * 1.6;
    sincos(float2(p.y * 2.9 + t * 0.35, p.y * 6.3 - t * 0.22 + 1.7), s, c);
    float a = (p.x + dot(s, float2(0.06, 0.022))) * k;
    float2 slope = float2(k, dot(c, float2(0.174, 0.1386)) * k);
    // Folds of different widths, that meet and part on the way down.
    sincos(float2(a * 0.41 + p.y * 1.7 + t * 0.21, a * 0.77 - p.y * 2.3 + 2.1 - t * 0.17), s, c);
    a += dot(s, float2(0.9, 0.5));
    slope += c.x * 0.9 * (slope * 0.41 + float2(0, 1.7)) + c.y * 0.5 * (slope * 0.77 - float2(0, 2.3));
    sincos(float2(a, a * 0.53 + p.y * 1.2 + 0.8 + t * 0.1), s, c);
    float round = sqrt(s.x * s.x + 0.3);
    return float3(round * 0.9 + s.y * 0.45, 0.9 * s.x * c.x / round * slope + 0.45 * c.y * (slope * 0.53 + float2(0, 1.2))) / Folds;
}

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = Turn(float2((uv.x - 0.5) * Aspect, uv.y - 0.5), radians(Angle));
    float3 cloth = Height(p, t);
    float h = cloth.x;
    float2 slope = cloth.yz * lerp(0.15, 1.1, Depth);
    float3 n = normalize(float3(-slope, 1)), light = normalize(float3(-0.55, -0.45, 0.75)), other = normalize(float3(0.8, 0.3, 0.6));
    float3 middle = normalize(light + float3(0, 0, 1));
    float day = saturate(dot(n, light) * 0.75 + 0.25), fill = saturate(dot(n, other));
    float streak = pow(saturate(dot(n, middle)), lerp(7, 34, Shine)), edge = pow(1 - n.z, 2);
    float low = 0.2 + 0.8 * smoothstep(0.1, 1.1, h * Folds + 0.1);
    float3 c = Cloth.rgb * (0.12 + 0.85 * day + 0.2 * fill) * lerp(1, low, Depth);
    c += Highlight.rgb * (streak * lerp(0.12, 0.5, Shine) + edge * fill * 0.35) * low;
    return float4(Unband(c, uv), 1);
}

//# Studio wall | Soft color | A quiet wall and floor in soft lamp light
input float Brightness = 0.5 (0 to 1);
input float Floor = 0.78 (0.5 to 1);
input float LampWidth = 0.5 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Wall = #33415F;
input color Lamp = #C9D8F5;
input color SideLamp = #8C6BC8;

float Spot(float2 d) { return exp(-dot(d, d)); }

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.3, x = (uv.x - 0.5) * Aspect, y = uv.y / max(Floor, 0.01);
    float ground = smoothstep(Floor - 0.09, Floor + 0.09, uv.y), below = uv.y - Floor;
    float wide = lerp(0.35, 1.1, LampWidth), sway = 0.05 * sin(t);
    // A lamp above: a cone that gets wider on the wall, and a flat pool on the floor.
    float cone = Spot(float2((x - sway) / (wide * lerp(0.45, 1, saturate(y))), (1 - y) * 0.75 + 0.1));
    float pool = Spot(float2((x + sway) / (wide * 1.15), (below - 0.05) * 4.5));
    float key = lerp(cone, pool, ground);
    float left = Spot(float2((x + 0.62 * Aspect) / 0.7, (uv.y - 0.45 - 0.08 * sin(t * 0.7)) * 1.3));
    float right = Spot(float2((x - 0.62 * Aspect) / 0.7, (uv.y - 0.45 - 0.08 * cos(t * 0.6)) * 1.3));
    float3 light = 0.22 + Lamp.rgb * key * 1.3 + SideLamp.rgb * (left + right) * 0.9 * (1 - 0.6 * ground);
    float3 c = Wall.rgb * light * lerp(0.5, 1.7, Brightness) * lerp(1, 0.8, ground);
    c *= 1 - 0.25 * dot(uv - 0.5, uv - 0.5) * 2;
    return float4(Unband(c, uv), 1);
}

//# Soft blob | Soft color | One round form that changes its shape slowly
input float Speed = 0.5 (0 to 2);
input float BlobSize = 0.6 (0.2 to 1.5);
input float Wobble = 0.5 (0 to 1);
input float Softness = 0.35 (0 to 1);
input color First = #5B3FC4;
input color Second = #C24A7E;
input color Back = #090A1A;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.8;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) + 0.03 * float2(sin(t * 0.23), cos(t * 0.31));
    float2 b = p / BlobSize;
    float wave = 0.15 * sin(b.x * 3.2 + t * 0.4) * cos(b.y * 2.8 + t * 0.3) + 0.12 * sin(b.x * 4.4 - b.y * 3.4 - t * 0.35)
        + 0.08 * sin(b.y * 5.2 + b.x * 2.1 + t * 0.45) + 0.05 * cos(b.x * 7 - t * 0.5);
    float r = BlobSize * (0.62 + Wobble * wave), far = length(p), wide = lerp(0.006, 0.55, Softness * Softness) * BlobSize + Unit.y;
    float cover = smoothstep(r + wide, r - wide, far);
    float k = saturate(0.5 + 0.28 * sin(b.x * 2.2 + t * 0.4 + b.y) + 0.34 * sin(b.y * 2.6 - t * 0.3 + b.x * 0.8));
    float3 fill = sqrt(lerp(First.rgb * First.rgb, Second.rgb * Second.rgb, smoothstep(0, 1, k)));
    // The light of a round body: bright at the top left, darker below.
    float2 q = p / max(r, 0.01);
    float3 n = float3(q, sqrt(saturate(1 - dot(q, q)))), light = normalize(float3(-0.5, -0.65, 0.6));
    float day = saturate(dot(n, light)), shine = pow(day, 9) * 0.14;
    fill = fill * (0.42 + 0.7 * day) + shine;
    float3 back = Back.rgb * (1.2 - 0.5 * length(uv - 0.5)) + fill * exp(-max(far - r, 0) * 5 / BlobSize) * 0.18;
    return float4(Unband(lerp(back, fill, cover), uv), 1);
}

//# Color cycle | Soft color | Colors that pass by, one after the other
input choice Colors = Own (Own, Rainbow);
input float Speed = 0.5 (0 to 2);
input float Angle = 25 (0 to 360);
input float Cycles = 0.8 (0.2 to 4);
input float Strength = 0.6 (0.1 to 1);
input color First = #2E5FD0;
input color Second = #8A3FC0;
input color Third = #17998F;

float4 Draw(float2 uv)
{
    float a = radians(Angle), t = frac(Time * Speed * 0.02);
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5);
    // A small bend, so the bands do not look like a ruler made them.
    float k = dot(p, float2(cos(a), sin(a))) / Aspect + 0.05 * sin(dot(p, float2(-sin(a), cos(a))) * 3 + t * 6.2832);
    k = k * Cycles - t;
    float3 w = 0.5 + 0.5 * cos(6.2832 * (k - float3(0, 1, 2) / 3)), c;
    if (Colors < 0.5) { w *= w; c = sqrt((First.rgb * First.rgb * w.x + Second.rgb * Second.rgb * w.y + Third.rgb * Third.rgb * w.z) / (w.x + w.y + w.z)); }
    else c = 0.12 + 0.88 * w * lerp(1, 0.8, w.y);
    c *= Strength * (1.08 - 0.5 * dot(uv - 0.5, uv - 0.5));
    return float4(Unband(c, uv), 1);
}

//# Prism light | Soft color | A beam of light that opens into a rainbow
input float Angle = 24 (-60 to 60);
input float Spread = 0.5 (0.1 to 1);
input float Brightness = 0.55 (0 to 1);
input float Saturation = 0.75 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Beam = #E8EEFF;
input color Back = #0A0D1C;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = float2(uv.x * Aspect, uv.y), split = float2(0.36 * Aspect, 0.36);
    float2 q = Turn(p - split, -radians(Angle) - 0.03 * sin(t * 0.13));
    // After the split the beam gets wider, with a soft bend and no corner.
    float past = 0.5 * (q.x + sqrt(q.x * q.x + 0.006));
    float wide = 0.022 + past * lerp(0.12, 0.75, Spread), across = q.y / wide;
    // The white beam has a soft middle. The rainbow is flat, so that red and violet are as strong as green.
    float a2 = across * across, beam = exp(-lerp(a2 * 1.6, a2 * a2 * 0.4, smoothstep(0, 0.35, q.x))), colored = smoothstep(-0.03, 0.4, q.x);
    // Red at one side, green in the middle, violet at the other.
    float hue = clamp(across * 0.24 + across * a2 * 0.05 + 0.38 + 0.03 * sin(t * 0.17), -0.02, 0.82);
    float3 rainbow = saturate(0.55 + 0.55 * cos(6.2832 * (hue - float3(0, 0.3333, 0.6667))));
    float3 c = lerp(Beam.rgb, rainbow * float3(1.35, 0.8, 1.2), colored * Saturation);
    // The colored light has slow streaks in it.
    float streak = 1 + colored * (0.12 * sin(across * 9 + t * 0.21) + 0.08 * sin(across * 17 - t * 0.16));
    float power = lerp(1, 0.75, colored) * exp(-past * 0.55) * smoothstep(-1.1, -0.2, q.x) * streak;
    float3 back = Back.rgb * (1.15 - 0.5 * uv.y);
    back += Beam.rgb * 0.10 * Brightness * exp(-dot(p - split, p - split) * 5);
    c = 1 - (1 - saturate(back)) * (1 - saturate(c * beam * power * lerp(0.15, 1.1, Brightness)));
    return float4(Unband(c, uv), 1);
}

//# Soft noise | Noise and clouds | Smooth patches, clouds or ripples in three colors
input choice Kind = Clouds (Smooth, Clouds, Ripples);
input float Speed = 0.5 (0 to 2);
input float PatternSize = 1 (0.3 to 3);
input float Contrast = 0.5 (0 to 1);
input color Low = #0A1026;
input color Middle = #26407A;
input color High = #7D8FC4;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.28, n = 0;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) / PatternSize + 0.15 * float2(sin(t * 0.13), cos(t * 0.11)), spin = Spin(t);
    [branch] if (Kind < 0.5) n = Flow(p * 2 + 4.3, spin) + 0.25 * Flow(p * 3.7 + 17.1, spin);
    else if (Kind < 1.5)
    {
        p += 0.08 * sin(p.yx * float2(4.1, 3.3) + t * 0.5);
        float2 q = p * 1.9 + 8.1;
        float a = 0.75;
        [unroll] for (int i = 0; i < 4; i++) { n += a * Flow(q, spin); q = Turn(q, 0.6) * 2.03 + 11.7; a *= 0.5; }
    }
    else
    {
        // Waves in five directions. Each one bends the next, so they look like light on water and not like a grid.
        float2 q = p * 8, way = float2(0.8, 0.6);
        [unroll] for (int i = 0; i < 5; i++)
        {
            float s, c;
            sincos(dot(q, way) + t * (0.9 + 0.17 * i) + i * 1.7, s, c);
            n += 0.3 * s;
            q += way.yx * float2(-0.55, 0.55) * c;
            way = Turn(way, 2.4) * 1.16;
        }
    }
    // A soft limit: the deepest and the brightest places keep their shape.
    n = n * lerp(0.7, 3.2, Contrast) - 0.25;
    float k = 0.5 + 0.5 * n / sqrt(1 + n * n);
    return float4(Unband(Mix3(k, Low.rgb, Middle.rgb, High.rgb), uv), 1);
}

//# Currents | Noise and clouds | Streams that flow around quiet places
input float Speed = 0.5 (0 to 2);
input float PatternSize = 1 (0.4 to 2.5);
input float Lines = 0.5 (0 to 1);
input color Deep = #04121F;
input color Water = #0F5470;
input color Light = #6CC5C9;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.35;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) * 1.8 / PatternSize + 6.4;
    float2 spin = Spin(t);
    p += 0.45 * float2(Flow(p * 0.8 + 13.1, spin), Flow(p * 0.8 + 27.7, spin));
    float3 flow = Flow3(p, spin);
    float n = flow.x;
    float2 slope = flow.yz;
    // The water goes along the lines of equal height. It is fast where the slope is steep.
    float fast = saturate(length(slope) * 0.55), k = smoothstep(0.05, 0.95, fast);
    float lines = 0.5 + 0.5 * sin(n * 46 - t * 2);
    lines = lines * lines * lines * smoothstep(0.25, 0.8, fast);
    float3 c = lerp(Deep.rgb, Water.rgb, k);
    c = lerp(c, Light.rgb, 0.22 * k * k * k + 0.45 * Lines * lines * k);
    return float4(Unband(c, uv), 1);
}

//# Mountain ridges | Noise and clouds | Land from above, cut by water, in low light
input float PatternSize = 1 (0.5 to 2.5);
input float Depth = 0.6 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Valley = #070B18;
input color Slope = #2B3F63;
input color Sunlight = #D9A98A;

// The height, and the slope of small valleys that run down a slope.
float3 Gullies(float2 p, float2 way)
{
    float2 side = float2(-way.y, way.x) * PI, i = floor(p), f = p - i;
    float4 sum = float4(0, 0, 0, 0.001);
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y), d = f - g - 0.2 - 0.6 * Hash2(i + g);
            float w = saturate(1 - dot(d, d) / 1.44), a = dot(d, side), s, c;
            w *= w;
            sincos(a, s, c);
            sum += w * float4(c, -s * side, 1);
        }
    return sum.xyz / sum.w;
}

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.12;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) * 1.5 / PatternSize + 9.2 + 0.35 * float2(sin(t * 0.5), cos(t * 0.37));
    float3 land = Flow3(p, float2(1, 0));
    float size = 3.4, power = 0.3;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float2 way = land.yz / sqrt(length(land.yz) + 0.05);
        land += Gullies(p * size + i * 13.7, way) * float3(1, size, size) * power * float3(1, 0.5, 0.5);
        size *= 2.03;
        power *= 0.45;
    }
    float a = 3.7 + 0.35 * sin(t * 1.3);
    float3 n = normalize(float3(-land.yz * lerp(0.1, 0.55, Depth), 1)), sun = normalize(float3(cos(a), sin(a), 0.8));
    float day = saturate(dot(n, sun) * 0.85 + 0.15), high = smoothstep(-0.7, 0.9, land.x);
    float3 c = lerp(Valley.rgb, Slope.rgb, high * 0.75 + 0.15) * (0.35 + 0.75 * day);
    c += Sunlight.rgb * pow(day, 3) * (0.10 + 0.35 * high);
    return float4(Unband(c, uv), 1);
}

//# Sand ripples | Noise and clouds | Fine curved lines, as the wind makes in sand
input float Angle = 70 (0 to 180);
input float LineWidth = 26 (10 to 80);
input float Bend = 0.45 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Shade = #150F22;
input color Sand = #7A5260;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5), lit = p;
    float a = radians(Angle), size = 3.2, thick = 6.2832 / (2 * LineWidth / 1080 * size);
    p *= size;
    p += Bend * 0.35 * sin(p.yx * float2(1.3, 1.1) + 0.6 * sin(p * 0.9 + 2) + float2(0.4, 2.2));
    float2 main_ = float2(cos(a), sin(a)), side = float2(-main_.y, main_.x), i = floor(p), f = p - i, sum = 0;
    // Each place has waves with an own direction. Their sum as an arrow gives lines that join and fork, all equally strong.
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y), h = Hash2(i + g + 40), at = g + 0.15 + 0.7 * h, d = f - at, way = main_ + side * ((h.x - 0.5) * 1.3 * Bend);
            float w = saturate(1 - dot(d, d) / 1.32), s, c;
            sincos(thick * (dot(way, d) + dot(main_, i + at)), s, c);
            sum += w * w * float2(c, s);
        }
    float far = length(sum);
    sum = sum / (far + 0.02);
    // The whole pattern moves a little, as an arrow that turns.
    sum = Turn(sum, t * 0.25);
    float wave = 0.5 + 0.5 * sum.x + 0.18 * sum.y * sum.x, clear_ = smoothstep(0.02, 0.35, far);
    float big = 0.5 + 0.5 * Flow(lit * 1.3 + 3.3, Spin(t * 0.08)) + 0.25 * dot(lit, float2(-0.5, -0.8));
    float k = saturate(lerp(0.5, wave, clear_ * 0.45)) * (0.3 + 0.9 * big);
    return float4(Unband(lerp(Shade.rgb, Sand.rgb, saturate(k)), uv), 1);
}

//# Cells | Noise and clouds | Round cells, stones or a net of lines that moves
input choice Style = Soft (Soft, Stones, Net);
input float Speed = 0.5 (0 to 2);
input float CellSize = 260 (80 to 700);
input float EdgeSoftness = 0.4 (0 to 1);
input color First = #0C1636;
input color Second = #4B3AA0;
input color Edge = #7C9BE8;

float4 Draw(float2 uv)
{
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) * 1080 / CellSize + 20, i = floor(p), f = p - i, near = 8, next = 8;
    float3 cell = float3(64, 64, 0);
    float t = Time * Speed * 0.6;
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y), h = Hash2(i + g), at = g + 0.5 + 0.34 * sin(t + 6.2832 * h) - f;
            float d = dot(at, at);
            if (d < cell.x) { cell = float3(d, cell.x, h.x); next = near; near = at; }
            else if (d < cell.y) { cell.y = d; next = at; }
        }
    cell.x = sqrt(cell.x);
    // The true distance to the line between two cells, so that a line has the same width everywhere.
    float2 side = next - near;
    float gap = dot(near + next, side) / max(length(side), 0.001), wide = lerp(0.04, 0.5, EdgeSoftness);
    float3 c;
    if (Style < 0.5)
    {
        // Near the next cell the color goes down, so two cells never meet in a hard line.
        float k = (1 - smoothstep(0, 0.95, cell.x)) * smoothstep(0, wide, gap) * (0.65 + 0.35 * cell.z);
        c = lerp(First.rgb, Second.rgb, k) + Edge.rgb * 0.22 * k * k * k;
    }
    else if (Style < 1.5)
    {
        // A stone is round: bright in its middle. The gap between stones is narrow, because the distance is true only near a line.
        c = lerp(First.rgb * 1.4, Second.rgb, cell.z) * (1.15 - 0.55 * cell.x) + Edge.rgb * 0.12 * saturate(1 - 1.6 * cell.x);
        c = lerp(First.rgb * 0.35, c, smoothstep(0.02, 0.05 + wide * 0.6, gap));
    }
    else
    {
        float thin = exp(-gap * gap * 1200), glow = exp(-gap / wide * 1.6);
        c = lerp(First.rgb, Second.rgb, 0.45 * glow + 0.12 * cell.z) + Edge.rgb * (0.4 * thin + 0.12 * glow);
    }
    return float4(Unband(c, uv), 1);
}

//# Marble | Noise and clouds | Dark polished stone with fine veins
input float PatternSize = 1 (0.4 to 2.5);
input float Veins = 0.5 (0 to 1);
input float Turbulence = 0.5 (0 to 1);
input float Speed = 0.3 (0 to 2);
input color Stone = #10131F;
input color Cloud = #47506F;
input color Vein = #C8A878;

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.3;
    float2 p = Turn(float2((uv.x - 0.5) * Aspect, uv.y - 0.5), 0.5) * 1.5 / PatternSize + 7.7;
    float2 spin = Spin(t);
    float a = Flow(p, spin), b = Flow(p * 2.03 + 11.3, spin), c1 = Flow(p * 4.1 + 23.9, spin), c2 = Flow(p * 8.3 + 3.1, spin);
    float rough = a + 0.5 * b + 0.25 * c1 + 0.12 * c2;
    float cloud = smoothstep(-1, 0.8, a - 0.5 * b + 0.4 * c1 + 0.2 * c2);
    float bend = lerp(0.6, 3.4, Turbulence);
    // A vein is where a bent wave goes through zero. Its width changes along the way, so it comes and goes.
    float w1 = abs(sin(p.x * 2.6 + p.y * 0.7 + rough * bend)), w2 = abs(sin(p.x * 1.3 - p.y * 2.9 + (rough + b) * bend * 0.55 + 2));
    float wide = lerp(0.015, 0.09, Veins) * saturate(0.5 + 1.1 * b + 0.5 * a);
    float fine = wide / (w1 + wide + 0.004) + 0.55 * wide / (w2 + wide * 0.6 + 0.004);
    float3 c = lerp(Stone.rgb, Cloud.rgb, cloud * cloud * (0.8 + 0.5 * c1));
    c = lerp(c, Vein.rgb, saturate(fine * fine * lerp(0.25, 0.8, Veins)));
    return float4(Unband(c, uv), 1);
}

//# Soft blocks | Noise and clouds | Large soft squares that change slowly
input float Speed = 0.5 (0 to 2);
input float BlockSize = 300 (60 to 600);
input float Softness = 0.6 (0 to 1);
input float Contrast = 0.4 (0 to 1);
input color Dark = #0B1230;
input color Bright = #3F62B0;

float Blocks(float2 p, float t)
{
    float2 i = floor(p), f = saturate((p - i - 0.5) / max(Softness, 0.02) + 0.5);
    f = f * f * (3 - 2 * f);
    float4 x = frac((i.x + float4(0, 1, 0, 1)) * 0.1031), y = frac((i.y + float4(0, 0, 1, 1)) * 0.1031), h;
    h = x * (y + 33.33) + y * (x + 33.33) + x * (x + 33.33);
    h = frac((x + y + 2 * h) * (x + h));
    // A block goes up and down between dark and bright, each with its own speed.
    float4 v = abs(frac(h + t * (0.1 + 0.16 * frac(h * 7.3))) * 2 - 1);
    v = v * v * (3 - 2 * v);
    float2 m = lerp(v.xz, v.yw, f.x);
    return lerp(m.x, m.y, f.y);
}

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.7;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) * 1080 / BlockSize + 30;
    float n = 0.62 * Blocks(p, t) + 0.38 * Blocks(p * 2 + 50.5, t * 1.2);
    n = smoothstep(0, 1, (n - 0.5) * lerp(0.4, 1.7, Contrast) + 0.42) * (1.1 - 0.5 * length(uv - 0.5));
    return float4(Unband(lerp(Dark.rgb, Bright.rgb, n), uv), 1);
}

//# Drifting fog | Noise and clouds | Slow fog that moves over a dark ground
input float Speed = 0.5 (0 to 2);
input float Amount = 0.55 (0 to 1);
input float Height = 0.7 (0.1 to 1);
input color Fog = #93A5C4;
input color FogShade = #45557A;
input color Back = #0A101E;

float4 Draw(float2 uv)
{
    float t = Time * Speed;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5);
    float3 c = Back.rgb * (1.25 - 0.5 * uv.y);
    float up = 1 - uv.y, open = 0;
    float2 spin = Spin(t * 0.15);
    // Two banks, the far one first. The near bank is larger and moves faster.
    [unroll] for (int i = 0; i < 2; i++)
    {
        float2 q = p * float2(1.4, 2.6) * (1.45 - 0.5 * i) + 12.3 + i * 21.7;
        q.x += (8 + 8 * i) * sin(t * 0.006 + i * 2.1);
        q += 0.2 * sin(q.yx * float2(1.7, 1.3) + t * 0.07);
        float n = Flow(q, spin) + 0.5 * Flow(q * 2.1 + 3.7, spin) + 0.24 * Flow(q * 4.3 + 9.1, spin);
        float top = lerp(smoothstep(Height + 0.35, Height - 0.45, up + 0.12 * n), 1, saturate(Height * 4 - 3));
        float thick = smoothstep(lerp(0.5, -1.7, Amount), lerp(1.6, 0.7, Amount), n) * top;
        float3 tone = lerp(FogShade.rgb, Fog.rgb, saturate(0.4 + 0.5 * n - 0.15 * i));
        c = lerp(c, tone, thick * 0.65);
    }
    return float4(Unband(c, uv), 1);
}

//# Nebula | Noise and clouds | Glowing gas and stars in deep space
input float Speed = 0.5 (0 to 2);
input float Gas = 0.55 (0 to 1);
input float Stars = 0.5 (0 to 1);
input color Core = #F0B892;
input color Body = #A83A66;
input color Veil = #2A3F9E;
input color Space = #05060F;

float3 StarsAt(float2 p, float cells, float t)
{
    p *= cells;
    float2 i = floor(p), h = Hash2(i + 70), d = p - i - 0.1 - 0.8 * h;
    float who = Hash3(i + 31).x, size = 0.9 + 1.7 * h.x * h.x;
    // A star is never smaller than a pixel, so it does not flicker in a small picture.
    float far = length(d) / cells / max(Unit.y * size, 1.2 / Size.y);
    float light = exp(-far * far * 1.4) * step(0.72, who) * (0.12 + 0.88 * h.x * h.x * h.x) * (0.8 + 0.2 * sin(t * 1.2 + who * 60));
    return lerp(float3(0.72, 0.82, 1), float3(1, 0.88, 0.75), h.y) * light;
}

float4 Draw(float2 uv)
{
    float t = Time * Speed * 0.25;
    float2 p = float2((uv.x - 0.5) * Aspect, uv.y - 0.5) + 0.12 * float2(sin(t * 0.09), cos(t * 0.07));
    float2 q = p * 1.35 + 3.9, spin = Spin(t * 0.6), w = float2(Flow(q * 1.1 + 7.7, spin), Flow(q * 1.1 + 19.3, spin));
    q += 0.5 * w;
    float a = Flow(q, spin), b = Flow(q * 2.1 + 5.1, spin), d1 = Flow(q * 4.4 + 13.9, spin), d2 = Flow(q * 9.1 + 2.2, spin);
    // Thin threads where the noise goes through zero make the gas look torn, not like cotton.
    float thread = (1 - saturate(abs(b) * 2.2)) * 0.5 + (1 - saturate(abs(d1) * 2)) * 0.28 + d2 * 0.12;
    float dense = saturate((a * 0.9 + 0.35 * b + 0.2 * d1 + lerp(-0.45, 0.75, Gas)) * 1.15) * (0.5 + 0.85 * thread);
    float dust = smoothstep(0.15, 1, w.y - 0.5 * b + 0.45 * d1 + 0.2 * d2);
    float veil = smoothstep(-0.9, 0.9, w.x + 0.4 * b);
    float3 c = Space.rgb + Veil.rgb * veil * lerp(0.15, 0.75, Gas) * (0.7 + 0.3 * thread);
    float3 stars = StarsAt(p + 4, 22, t) * 0.8 + StarsAt(p * 1.02 + 9, 47, t) * 0.5;
    c += stars * Stars * 2 * (1 - 0.75 * saturate(dense)) * (1 - 0.6 * dust);
    c = lerp(c, Body.rgb, smoothstep(0.08, 0.95, dense) * 0.8);
    c = lerp(c, Core.rgb, smoothstep(0.4, 1.05, dense) * 0.7);
    // Dust takes away more blue than red.
    c *= 1 - dust * float3(0.55, 0.66, 0.72);
    return float4(Unband(c, uv), 1);
}

//# Dot grid | Patterns | Rows of dots that swell as light passes
input float CellSize = 48 (16 to 160);
input float DotSize = 11 (2 to 80);
input float Speed = 0.5 (0 to 2);
input color Dots = #5EEAD4;
input color Back = #0B1626;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, cell = floor(p / CellSize) + 0.5, at = cell * CellSize / 1080;
    float t = Time * Speed;
    float swell = 0.5 + 0.5 * sin(at.x * 2.1 + at.y * 1.3 + 2.4 * Waves(at * 1.1 + 2 * float2(cos(t * 0.07), sin(t * 0.07)) + 9) - t);
    float r = min(DotSize * (0.28 + 0.34 * swell), CellSize * 0.48), pixels = r * Unit.y * Size.y;
    // A dot that is smaller than a pixel gets weaker, not larger.
    float dot_ = Cover(length(p - cell * CellSize) - r) * saturate(pixels * pixels * 3.1);
    float2 m = uv - 0.5;
    float3 c = Back.rgb * (1.35 - 1.5 * dot(m, m)) + Dots.rgb * 0.02;
    c = lerp(c, Dots.rgb, dot_ * (0.10 + 0.42 * swell * swell));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Grid | Patterns | Thin lines, and squares that light up slowly
input float CellSize = 90 (30 to 300);
input float LineWidth = 1.5 (0.5 to 12);
input float Angle = 0 (-90 to 90);
input float Speed = 0.5 (0 to 2);
input color Lines = #7DD3FC;
input color Back = #0A1428;

float4 Draw(float2 uv)
{
    float2 p = Turn((uv - 0.5) / Unit, radians(Angle)), q = p / CellSize, cell = floor(q), f = (0.5 - abs(q - cell - 0.5)) * CellSize;
    float t = Time * Speed;
    float2 m = uv - 0.5, h = Hash2(cell + 200);
    float light = 0.5 + 0.5 * Waves(p / 700 + 2 * float2(cos(t * 0.06), sin(t * 0.06)) + 5);
    float lit = pow(0.5 + 0.5 * sin(t * (0.35 + 0.3 * h.y) + h.x * 6.2832), 5) * step(0.55, h.y);
    float3 c = Back.rgb * (1.4 - 1.6 * dot(m, m)) + Lines.rgb * 0.06 * light;
    c += Lines.rgb * lit * 0.15 * (0.4 + 0.6 * light);
    float lines = max(Stroke(f.x, LineWidth), Stroke(f.y, LineWidth));
    c = lerp(c, Lines.rgb, lines * (0.08 + 0.32 * light * light));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Honeycomb | Patterns | Six-sided cells with a slow glow
input float CellSize = 130 (40 to 400);
input float Gap = 7 (1 to 40);
input float Speed = 0.5 (0 to 2);
input color Glow = #F59E0B;
input color Cell = #3B2A55;
input color Back = #120C1F;

float4 Draw(float2 uv)
{
    const float2 s = float2(1, 1.7320508);
    float2 p = (uv - 0.5) / Unit, q = p / CellSize;
    float2 a = q - s * floor(q / s + 0.5), b = q - s * (floor(q / s) + 0.5), g = dot(a, a) < dot(b, b) ? a : b, id = q - g;
    float edge = (0.5 - max(abs(g.x), dot(abs(g), s * 0.5))) * CellSize - Gap * 0.5;
    float t = Time * Speed;
    float2 at = id * CellSize / 1080, h = Hash2(floor(id * float2(2, 1.1547) + 0.5) + 300);
    float light = saturate(0.5 + 0.75 * Waves(at * 1.5 + 2 * float2(cos(t * 0.08), sin(t * 0.08)) + 3) + 0.10 * sin(t * 0.7 + h.x * 6.2832));
    light *= light;
    float inside = Cover(-edge);
    // The inner light is strongest at the rim, as in a lamp behind a cell.
    float rim = exp(-max(edge, 0) / (CellSize * 0.10));
    float2 m = uv - 0.5;
    float3 c = Back.rgb + Glow.rgb * 0.05 * light;
    float3 face = Cell.rgb * (0.42 + 0.16 * h.y - 0.18 * g.y) + Glow.rgb * light * (0.13 + 0.42 * rim);
    c = lerp(c, face, inside) * (1.05 - 0.9 * dot(m, m));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Triangles | Patterns | Facets like folded paper, with moving light
input float CellSize = 220 (60 to 600);
input float Contrast = 0.5 (0 to 1);
input float LineWidth = 1 (0 to 10);
input float Speed = 0.5 (0 to 2);
input color Light = #38BDF8;
input color Shade = #312E81;

float4 Draw(float2 uv)
{
    float high = CellSize * 0.8660254, t = Time * Speed;
    float2 p = (uv - 0.5) / Unit, q = float2(p.x / CellSize - p.y / high * 0.5, p.y / high), cell = floor(q), f = q - cell;
    float upper = step(1, f.x + f.y);
    float3 sides = upper > 0.5 ? float3(1 - f, f.x + f.y - 1) : float3(f, 1 - f.x - f.y);
    float edge = min(sides.x, min(sides.y, sides.z)) * high;
    float2 mid = cell + (upper + 1) / 3, at = float2(mid.x + mid.y * 0.5, mid.y * 0.8660254) * CellSize / 1080;
    float h = Hash(cell + upper * 57 + 200);
    float2 drift = 2 * float2(cos(t * 0.07), sin(t * 0.07)) + 4;
    float wave = 0.5 + 0.5 * Waves(at * 0.9 + drift);
    float tone = saturate(wave + Contrast * (0.175 * sin(t * 0.6 + h * 6.2832) + 0.22 * (upper - 0.5)));
    // At the edge itself both triangles have the tone of the wave, so the edge has no steps.
    tone = lerp(tone, saturate(0.5 + 0.5 * Waves(p / 1200 + drift)), Stroke(edge, 1.4 / (Unit.y * Size.y)));
    float2 m = uv - 0.5;
    float3 c = lerp(Shade.rgb * 0.45, Light.rgb * 0.55 + Shade.rgb * 0.12, tone * tone);
    c += Light.rgb * Stroke(edge, LineWidth) * 0.16;
    c *= 1.0 - 0.9 * dot(m, m);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Bricks | Patterns | A dark brick wall with a warm lamp on it
input float BrickSize = 74 (30 to 240);
input float Gap = 7 (1 to 30);
input float Rough = 0.5 (0 to 1);
input float Speed = 0.4 (0 to 2);
input color Brick = #5B4A4A;
input color Mortar = #17171C;
input color Lamp = #FFB976;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, size = float2(BrickSize * 2.7, BrickSize), q = p / size;
    float row = floor(q.y);
    q.x += 0.5 * (row - 2 * floor(row * 0.5));
    float2 cell = floor(q), f = (q - cell - 0.5) * size, h = Hash2(cell + 300);
    float round = min(BrickSize * 0.07, 10);
    float2 e = abs(f) - size * 0.5 + Gap * 0.5 + round;
    float grain = Noise(p / 5 + 400) * 0.55 + Noise(p / 17 + 90) * 0.45 - 0.5;
    float d = length(max(e, 0)) + min(max(e.x, e.y), 0) - round + grain * Rough * 3;
    float inside = Cover(d), t = Time * Speed;
    // The light comes from above, so the upper rim of a brick is bright and the lower one is dark.
    float rim = exp(min(d, 0) / 5) * clamp(-f.y / BrickSize * 2, -1, 1);
    float2 lamp = (uv - float2(0.5 + 0.30 * sin(t * 0.21), 0.10 + 0.08 * sin(t * 0.33))) * float2(Aspect, 1);
    float light = exp(-dot(lamp, lamp) * 2.4);
    float3 c = Brick.rgb * (0.62 + 0.34 * (h.x - 0.5) + grain * Rough * 0.45 + rim * 0.30);
    c = lerp(Mortar.rgb * (0.9 + grain * Rough * 0.5), c, inside);
    c *= 0.30 + Lamp.rgb * light * 1.25;
    return float4(saturate(Unband(c, uv)), 1);
}

//# Checkerboard | Patterns | Two quiet tones with a slow shine
input float CellSize = 135 (40 to 540);
input float Angle = 45 (-90 to 90);
input float Shine = 0.5 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Light = #2F4B6E;
input color Dark = #1B2C47;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, q = Turn(p, radians(Angle)) / CellSize, f = (0.5 - abs(q - floor(q) - 0.5)) * CellSize;
    float2 cell = floor(q);
    float odd = cell.x + cell.y - 2 * floor((cell.x + cell.y) * 0.5), t = Time * Speed;
    // Half of the other tone at the edge itself gives a line without steps.
    float edge = Cover(-min(f.x, f.y));
    float tone = lerp(1 - odd, odd, edge);
    float2 m = uv - 0.5, h = Hash2(cell + 200);
    float glow = saturate(0.5 + 0.8 * Waves(p / 800 + 2 * float2(cos(t * 0.09), sin(t * 0.09)) + 7));
    float tile = 0.5 + 0.5 * sin(t * 0.5 + h.x * 6.2832);
    float3 c = lerp(Dark.rgb, Light.rgb, tone);
    c *= 0.80 + Shine * (0.75 * glow * glow + 0.22 * tile * edge) + 0.10 * (f.y / CellSize);
    c *= 1.05 - 1.1 * dot(m, m);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Stripes | Patterns | Wide bands like layers of paper
input float BandSize = 190 (30 to 600);
input float Angle = 30 (-90 to 90);
input float Depth = 0.5 (0 to 1);
input float Speed = 0.4 (0 to 2);
input color High = #0E7490;
input color Low = #1E1B4B;

float4 Draw(float2 uv)
{
    // The stripes start again after 64 bands, so the numbers stay small in a long service.
    float2 p = Turn((uv - 0.5) / Unit, radians(-Angle));
    float x = p.x / BandSize + frac(Time * Speed * 24 / BandSize / 64) * 64 + 64, band = floor(x), f = (x - band) * BandSize;
    float a = fmod(band, 64), b = fmod(band + 63, 64);
    float tone = 0.5 + 0.5 * sin(a * 0.98175 + 0.6 * sin(a * 2.9452)), before = 0.5 + 0.5 * sin(b * 0.98175 + 0.6 * sin(b * 2.9452));
    float2 m = uv - 0.5;
    // Each band lies under the one before it and gets its shadow.
    float shadow = exp(-f / (BandSize * 0.16)) * 0.65 * Depth;
    float3 now = lerp(Low.rgb, High.rgb, tone) * (1 - shadow) * (0.86 + 0.22 * Depth * f / BandSize);
    float3 last = lerp(Low.rgb, High.rgb, before) * (0.86 + 0.22 * Depth);
    float3 c = lerp(last, now, Cover(-f));
    c *= (0.92 + 0.25 * Waves(p / 900 + 3)) * (1.02 - 0.9 * dot(m, m));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Chevrons | Patterns | Zigzag lines, and a light that moves up
input float Spacing = 72 (24 to 240);
input float LineWidth = 9 (1 to 80);
input float Zigzag = 320 (80 to 1920);
input float Speed = 0.5 (0 to 2);
input color Lines = #FDA4AF;
input color Back = #2A1030;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, m = uv - 0.5;
    float t = Time * Speed, fold = abs(frac(p.x / Zigzag) - 0.5) * Zigzag;
    // A slope of 0.6: times 0.857 gives the true distance to the line.
    float y = (p.y + fold * 0.6) / Spacing + frac(t * 0.10);
    float d = abs(frac(y) - 0.5) * Spacing * 0.857;
    float at = (p.y + fold * 0.6) / 1080;
    float wave = 0.5 + 0.5 * sin(at * 4.2 + t * 0.5 + 1.6 * Waves(p / 900 + 6));
    float side = 0.5 + 0.5 * step(0.5, frac(p.x / Zigzag));
    float3 c = Back.rgb * (1.25 - 1.2 * dot(m, m)) + Lines.rgb * 0.05 * wave;
    c = lerp(c, Lines.rgb, Stroke(d, min(LineWidth, Spacing * 0.8)) * (0.05 + 0.30 * wave * wave) * (0.62 + 0.38 * side));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Cubes | Patterns | Stacked blocks in quiet colors
input float CellSize = 170 (60 to 500);
input float Variety = 0.5 (0 to 1);
input float Speed = 0.5 (0 to 2);
input color Top = #6D83C9;
input color Side = #4C3A78;
input color Shade = #16142E;

float4 Draw(float2 uv)
{
    const float2 s = float2(1, 1.7320508);
    float2 p = (uv - 0.5) / Unit, q = p / CellSize;
    float2 a = q - s * floor(q / s + 0.5), b = q - s * (floor(q / s) + 0.5), g = dot(a, a) < dot(b, b) ? a : b, id = q - g;
    float t = Time * Speed, h = Hash(floor(id * float2(2, 1.1547) + 0.5) + 200);
    float light = saturate(0.5 + 0.8 * Waves(id * CellSize / 1080 * 1.2 + 2 * float2(cos(t * 0.07), sin(t * 0.07)) + 8) + 0.35 * Variety * sin(t * 0.5 + h * 6.2832));
    // The three faces meet in the middle of a six-sided cell. Soft steps between them hide the pixels of the edges.
    float roof = (g.y + abs(g.x) * 0.57735) * 0.8660254 * CellSize;
    float up = Cover(roof), right = Cover(-g.x * CellSize);
    float3 left = lerp(Shade.rgb, Side.rgb, 0.34 + 0.30 * light - 0.30 * g.y);
    float3 east = lerp(Shade.rgb, Side.rgb, 0.10 + 0.14 * light - 0.22 * g.y);
    float3 top = lerp(Side.rgb, Top.rgb, 0.25 + 0.75 * light) * (0.56 + 0.24 * light - 0.25 * g.y);
    float3 c = lerp(lerp(left, east, right), top, up);
    float edge = min(abs(roof), g.y > 0 ? abs(g.x) * CellSize : 1000);
    c += Top.rgb * Stroke(edge, 2) * 0.12;
    // The far edge of a top lies on another cube. One line in a color that both cubes know hides its steps.
    float rim = (0.5 - dot(abs(g), s * 0.5)) * CellSize;
    c = lerp(c, lerp(Side.rgb, Top.rgb, 0.3) * 0.62, Stroke(rim, max(1.6, 1.6 / (Unit.y * Size.y))));
    float2 m = uv - 0.5;
    c *= 0.92 - 0.8 * dot(m, m);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Winding lines | Patterns | Round lines that join to a quiet maze
input float CellSize = 190 (50 to 500);
input float LineWidth = 5 (1 to 60);
input float Lines = 3 (1 to 5);
input float Speed = 0.5 (0 to 2);
input color Bright = #A7F3D0;
input color Back = #0B2A2A;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, q = p / CellSize, cell = floor(q), f = q - cell, m = uv - 0.5;
    if (Hash(cell + 230) > 0.5) f.x = 1 - f.x;
    float r = min(length(f), length(f - 1)) - 0.5;
    // The lines stay near the middle of the arc, so the two arcs of a square never meet.
    float count = floor(Lines + 0.5), gap = 0.40 / count, k = r / gap + (count - 1) * 0.5;
    float d = abs(k - clamp(floor(k + 0.5), 0, count - 1)) * gap * CellSize;
    float t = Time * Speed;
    float light = saturate(0.5 + 0.8 * Waves(p / 620 + 2 * float2(cos(t * 0.09), sin(t * 0.09)) + 2));
    float3 c = Back.rgb * (1.2 - 1.3 * dot(m, m)) + Bright.rgb * 0.05 * light;
    c = lerp(c, Bright.rgb, Stroke(d, min(LineWidth, gap * CellSize * 0.7)) * (0.06 + 0.36 * light * light));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Woven cloth | Patterns | Threads that go over and under
input float ThreadSize = 72 (12 to 240);
input float Gap = 0.12 (0 to 0.6);
input float Angle = 45 (-90 to 90);
input float Speed = 0.4 (0 to 2);
input color Across = #6B5B73;
input color Along = #3F4A6B;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, q = Turn(p, radians(Angle)) / ThreadSize, cell = floor(q), f = q - cell - 0.5, m = uv - 0.5;
    float over = cell.x + cell.y - 2 * floor((cell.x + cell.y) * 0.5), wide = 0.5 - Gap * 0.5, t = Time * Speed;
    float2 a = abs(f), on = float2(Cover((a.y - wide) * ThreadSize), Cover((a.x - wide) * ThreadSize));
    // A thread is round, and it goes down where the next one lies over it.
    float2 round = sqrt(saturate(1 - pow(float2(a.y, a.x) / wide, 2) * 0.85));
    float2 rise = 0.5 + 0.5 * cos(f * PI) * (over > 0.5 ? float2(1, -1) : float2(-1, 1));
    float2 fine = float2(Noise(q * float2(1.5, 14) + 300), Noise(q * float2(14, 1.5) + 300));
    float2 light = round * (0.38 + 0.56 * rise) * (0.86 + 0.28 * fine);
    float4 h = float4(Across.rgb * light.x, 1) * on.x, v = float4(Along.rgb * light.y, 1) * on.y;
    float4 cloth = over > 0.5 ? Over(h, v) : Over(v, h);
    float glow = saturate(0.55 + 0.7 * Waves(p / 850 + 2 * float2(cos(t * 0.09), sin(t * 0.09)) + 5));
    float3 c = cloth.rgb + Along.rgb * 0.12 * (1 - cloth.a);
    c *= (0.62 + 0.62 * glow) * (1.0 - 0.9 * dot(m, m));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Sunburst | Patterns | Wide rays that turn slowly around a point
input float Rays = 14 (3 to 40);
input float Softness = 0.35 (0 to 1);
input float SourceX = 0.5 (-0.2 to 1.2);
input float SourceY = 1.05 (-0.2 to 1.2);
input float Speed = 0.4 (-2 to 2);
input color Light = #F59E5B;
input color Back = #3B1D4A;

float4 Draw(float2 uv)
{
    float2 q = (uv - float2(SourceX, SourceY)) * float2(Aspect, 1);
    float r = length(q), count = floor(Rays + 0.5), wide = 2 * PI / count;
    float a = atan2(q.y, q.x + (r < 0.00001 ? 0.00001 : 0)) + frac(Time * Speed * 0.02 * count / (2 * PI)) * wide;
    float k = frac(a / wide), side = (0.25 - abs(k - 0.5)) * wide;
    // A hard edge is one pixel soft. Softness makes it a part of the ray.
    float hard = Cover(-side * r * 1080), soft = smoothstep(-0.25, 0.25, side / wide);
    float ray = lerp(hard, soft, saturate(Softness * 1.6));
    ray = lerp(ray, 0.5, exp(-r * 14));
    float fade = exp(-r * 0.95), glow = exp(-r * 3.2);
    float3 c = Back.rgb * (0.75 + 0.35 * fade) + Light.rgb * (ray * fade * 0.30 + glow * 0.42);
    return float4(saturate(Unband(c, uv)), 1);
}

//# Spiral | Patterns | Soft arms that turn slowly to the middle
input float Arms = 3 (1 to 12);
input float Spacing = 210 (40 to 800);
input float Softness = 0.7 (0 to 1);
input float Speed = 0.4 (-2 to 2);
input color Light = #7C6BD6;
input color Back = #14122B;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit;
    float r = length(p), count = floor(Arms + 0.5), a = atan2(p.y, p.x + (r < 0.001 ? 0.001 : 0)) / (2 * PI);
    // The arms are wider far from the middle.
    float bend = sqrt(r / Spacing) * 2.2 * sqrt(1080 / Spacing) * 0.45;
    float k = frac(a * count + bend * 1.3 + frac(Time * Speed * 0.05)), side = 0.25 - abs(k - 0.5);
    float slope = length(float2(count / (2 * PI * max(r, 1)), 0.6435 * sqrt(1080 / Spacing) / sqrt(max(r, 1) * Spacing)));
    float hard = Cover(-side / slope), soft = 0.5 + 0.5 * sin(side * 2 * PI);
    float arm = lerp(hard, soft * soft, saturate(Softness * 1.3));
    arm = lerp(0.4, arm, smoothstep(0, 260, r));
    float far = exp(-r / 1000);
    float3 c = Back.rgb * (0.8 + 0.5 * far) + Light.rgb * (arm * 0.33 * (0.35 + 0.65 * far) + 0.14 * exp(-r / 240));
    return float4(saturate(Unband(c, uv)), 1);
}

//# Scratched metal | Patterns | Dark metal with fine lines that catch light
input float Amount = 0.6 (0 to 1);
input float LineWidth = 1.4 (0.5 to 6);
input float Speed = 0.4 (0 to 2);
input color Metal = #2B3442;
input color Light = #CFE3FF;

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) / Unit, m = uv - 0.5;
    float t = Time * Speed;
    float2 lamp = float2(520 * sin(t * 0.17), -330 + 160 * cos(t * 0.23)), to = p - lamp;
    float near = exp(-dot(to, to) / 700000), marks = 0;
    float2 way = to / (length(to) + 90);
    for (int i = 0; i < 4; i++)
    {
        // Each cell has one scratch that stays in it, so no cell must look at its neighbors.
        float2 q = Turn(p, i * 0.71 + 0.2) / (125 + i * 48) + i * 7.7 + 60, cell = floor(q), h = Hash2(cell + i * 19);
        float wide = 125 + i * 48;
        float2 along = frac(h * 7.3) - 0.5, g = q - cell - 0.5;
        along /= max(length(along), 0.001);
        g = float2(dot(g, along), along.x * g.y - along.y * g.x);
        g.y += (h.y - 0.5) * 0.3 + (h.x - 0.5) * g.x * g.x * 0.5;
        // A scratch shines when it lies across the way of the light.
        float across = 1 - abs(dot(Turn(along, -i * 0.71 - 0.2), way)), on = step(1 - Amount, frac(h.x * 5.3 + h.y));
        marks += Stroke(g.y * wide, LineWidth * (0.5 + h.y * 0.6)) * smoothstep(0.42, 0.18, abs(g.x)) * on * (0.12 + 0.88 * across * across * across * across);
    }
    float brushed = Noise(float2(p.x / 260, p.y / 2.2) + 700) * 0.6 + Noise(float2(p.x / 90, p.y / 5) + 300) * 0.4;
    float3 c = Metal.rgb * (0.50 + 0.22 * brushed + 0.75 * near) * (1.05 - 0.8 * dot(m, m));
    c += Light.rgb * min(marks, 1.2) * (0.10 + 0.60 * near);
    return float4(saturate(Unband(c, uv)), 1);
}
