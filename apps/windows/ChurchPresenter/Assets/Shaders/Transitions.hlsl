// The transitions of the app. A line "//# Name | Category | note" starts each one. Progress 0 is the old picture and 1 is the new one.

//# Dissolve | Dissolves | One picture goes over into the other
float4 Draw(float2 uv) { return lerp(From(uv), To(uv), Progress); }

//# Fade | Dissolves | The old one goes, then the new one comes
float4 Draw(float2 uv) { return From(uv) * saturate(1 - Progress * 2) + To(uv) * saturate(Progress * 2 - 1); }

//# Cross Hatch | Dissolves | Drawn with crossed lines
input float Lines = 60 (10 to 200);

float4 Draw(float2 uv)
{
    float2 p = uv * float2(Aspect, 1) * Lines;
    float a = Noise(float2((p.x + p.y) * 1.4, floor((p.x - p.y) * 0.08) * 3.1)), b = Noise(float2((p.x - p.y) * 1.4, floor((p.x + p.y) * 0.08) * 5.7));
    float t = max(smoothstep(a - 0.05, a, Progress * 1.05), smoothstep(b - 0.05, b, Progress * 1.6 - 0.55));
    return lerp(From(uv), To(uv), t);
}

//# Random Pixels | Dissolves | Each point changes at its own moment
input float Grain = 3 (1 to 20);

float4 Draw(float2 uv) { return Hash(floor(uv / Unit / Grain)) < Progress ? To(uv) : From(uv); }

//# Random Squares | Dissolves | Squares change one after the other
input float Squares = 9 (2 to 40);
input float Softness = 0.3 (0.001 to 1);

float4 Draw(float2 uv)
{
    float at = Hash(floor(uv * float2(Aspect, 1) * floor(Squares)) + 0.37);
    float edge = Progress * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, at));
}

//# Wave Dissolve | Dissolves | A wave carries the picture over
input float Waves = 10 (1 to 40);
input float Strength = 0.03 (0 to 0.2);

float4 Draw(float2 uv)
{
    float k = sin(Progress * PI) * Strength;
    float2 d = float2(sin(uv.y * Waves + Progress * 9), cos(uv.x * Waves + Progress * 9)) * k;
    return lerp(FromEdge(uv + d), ToEdge(uv - d), Ease(Progress));
}

//# Ripple | Dissolves | Rings on water
input float Rings = 40 (5 to 120);
input float Strength = 0.03 (0 to 0.2);

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) * float2(Aspect, 1);
    float r = length(p), k = sin(Progress * PI) * Strength;
    float2 d = p / max(r, 0.001) * sin(r * Rings - Progress * 18) * k;
    return lerp(FromEdge(uv + d), ToEdge(uv + d), Ease(Progress));
}

//# Noise Dissolve | Dissolves | Soft clouds open to the new picture
input float Scale = 2 (0.5 to 12);
input float Softness = 0.5 (0.001 to 1);
input float Drift = 0.4 (0 to 2);

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) * float2(Aspect, 1) * Scale + 40;
    p.x += Progress * Drift;
    float2 bend = float2(Noise(p * 1.4 + 7.3), Noise(p * 1.4 + 31.9)) * 2 - 1;
    // Each finer size is turned, so that the squares of the noise do not show.
    float2 fine = Turn(p, 0.6) + bend * 0.2, finer = Turn(p, 1.3) + bend * 0.1;
    float n = Waves(p + bend * 0.25) + 0.6 * (Noise(fine * 2.6) - 0.5), edge = Progress * (1 + Softness);
    // The finest sizes change this by 0.195 at most. Where one picture shows alone with and without them, they cost time for nothing.
    [branch] if (smoothstep(-0.75, 0.75, n - 0.195) < edge && smoothstep(-0.75, 0.75, n + 0.195) > edge - Softness) n += 0.26 * (Noise(finer * 5.7) - 0.5) + 0.13 * (Noise(fine * 12.7) - 0.5);
    // The noise has few very low and very high values. This spreads them, so that the change has the same speed all the time.
    n = smoothstep(-0.75, 0.75, n);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, n));
}

//# Random Bars | Dissolves | Bars change one after the other, in no order
input choice Bars = Upright (Upright, Flat);
input float Count = 28 (3 to 100);
input float Softness = 0.35 (0.001 to 1);

float4 Draw(float2 uv)
{
    // Each border moves by its own amount, so the bars do not have the same width.
    float x = (Bars < 0.5 ? uv.x : uv.y) * floor(Count), i = floor(x), f = (x - floor(x));
    float low = (Hash(float2(i, 3.7)) - 0.5) * 0.7, high = 1 + (Hash(float2(i + 1, 3.7)) - 0.5) * 0.7;
    if (f < low) i -= 1; else if (f > high) i += 1;
    float edge = Progress * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, Hash(float2(i + 0.37, 8.1))));
}

//# Fade Black | Color | Through black
float4 Draw(float2 uv)
{
    float4 c = lerp(From(uv), To(uv), smoothstep(0.4, 0.6, Progress));
    return float4(c.rgb * abs(2 * Progress - 1), c.a);
}

//# Fade White | Color | Through white
float4 Draw(float2 uv)
{
    float4 c = lerp(From(uv), To(uv), smoothstep(0.4, 0.6, Progress));
    return float4(lerp(c.aaa, c.rgb, abs(2 * Progress - 1)), c.a);
}

//# Fade Gray | Color | Loses its color, then the new color comes
float4 Draw(float2 uv)
{
    float4 c = lerp(From(uv), To(uv), smoothstep(0.25, 0.75, Progress));
    return float4(lerp(Luma(c.rgb), c.rgb, abs(2 * Progress - 1)), c.a);
}

//# Fade Dark | Color | Darker in the middle
input float Amount = 0.7 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = lerp(From(uv), To(uv), Ease(Progress));
    return float4(c.rgb * (1 - Amount * sin(Progress * PI)), c.a);
}

//# Fade Bright | Color | Brighter in the middle
input float Amount = 0.7 (0 to 1);

float4 Draw(float2 uv)
{
    float4 c = lerp(From(uv), To(uv), Ease(Progress));
    float k = Amount * sin(Progress * PI);
    return float4(min(c.rgb * (1 + 3 * k) + c.a * k * 0.15, c.a), c.a);
}

//# Color Burn | Color | Dark parts burn through first
input color Burn = #F97316;

float4 Draw(float2 uv)
{
    float4 a = From(uv), b = To(uv);
    float edge = Progress * 1.4 - 0.2, l = Luma(a.rgb) * 0.7 + Fbm(uv * float2(Aspect, 1) * 4) * 0.3;
    float t = smoothstep(edge + 0.15, edge - 0.15, l);
    t = lerp(t, Progress < 0.5 ? 0 : 1, smoothstep(0.42, 0.5, abs(Progress - 0.5)));
    float4 c = lerp(a, b, t);
    float hot = t * (1 - t) * 4;
    return float4(lerp(c.rgb, Burn.rgb * c.a, hot * 0.85), c.a);
}

//# Color Push | Color | A band of color pushes the old one out
input choice Direction = Left (Left, Right, Up, Down);
input color Band = #2563EB;

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction);
    float x = p.x + Ease(Progress) * 2;
    if (x < 1) return From(Unlay(float2(x, p.y), Direction));
    if (x < 2) return Band * max(From(uv).a, To(uv).a);
    return To(Unlay(float2(x - 2, p.y), Direction));
}

//# Color Warp | Color | A turn with colors that move apart
input float Turns = 0.4 (0 to 2);
input float Split = 0.03 (0 to 0.2);

float2 Bend(float2 uv, float k)
{
    float2 p = (uv - 0.5) * float2(Aspect, 1);
    p = Turn(p, k * Turns * 6.28 * exp(-length(p) * 2.5));
    return p / float2(Aspect, 1) + 0.5;
}
float4 Mixed(float2 uv, float t) { return lerp(FromEdge(Bend(uv, t)), ToEdge(Bend(uv, t - 1)), smoothstep(0.3, 0.7, t)); }
float4 Draw(float2 uv)
{
    float2 d = (uv - 0.5) * Split * sin(Progress * PI) * 2;
    float4 r = Mixed(uv + d, Progress), g = Mixed(uv, Progress), b = Mixed(uv - d, Progress);
    return float4(r.r, g.g, b.b, max(g.a, max(r.a, b.a)));
}

//# Film Burn | Color | Warm light leaks over the picture
input color Light = #FB923C;
input float Strength = 1 (0 to 2);

float4 Draw(float2 uv)
{
    float4 c = lerp(From(uv), To(uv), smoothstep(0.35, 0.65, Progress));
    float k = sin(Progress * PI);
    float n = Fbm(float2(uv.x * Aspect * 1.6 - Progress * 2.5, uv.y * 1.2 + Progress));
    float leak = saturate(smoothstep(0.75 - 0.55 * k, 1.15 - 0.55 * k, n + 0.25 * k) * k * 2.2 * Strength);
    float3 hot = lerp(Light.rgb, float3(1, 0.97, 0.88), leak * leak);
    return float4(lerp(c.rgb, hot * c.a, leak), c.a);
}

//# Wipe | Wipes | A soft line moves over the picture
input choice Direction = Left (Left, Right, Up, Down);
input float Softness = 0.08 (0.001 to 1);

float4 Draw(float2 uv)
{
    float edge = 1 - Ease(Progress) * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge + Softness, Lay(uv, Direction).x));
}

//# Door Wipe | Wipes | Opens from the middle
input choice Axis = Across (Across, Down);
input float Softness = 0.05 (0.001 to 1);

float4 Draw(float2 uv)
{
    float d = abs((Axis < 0.5 ? uv.x : uv.y) - 0.5) * 2, edge = Ease(Progress) * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, d));
}

//# Iris | Wipes | A circle that opens
input float Softness = 0.05 (0.001 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 center = float2(CenterX, CenterY), far = max(center, 1 - center) * float2(Aspect, 1);
    float d = length((uv - center) * float2(Aspect, 1)) / length(far), edge = Ease(Progress) * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, d));
}

//# Square Wipe | Wipes | Small squares grow along a line
input choice Direction = Left (Left, Right, Up, Down);
input float Squares = 12 (3 to 40);

float4 Draw(float2 uv)
{
    float2 p = uv * float2(Aspect, 1) * floor(Squares), cell = (floor(p) + 0.5) / floor(Squares) / float2(Aspect, 1);
    float grown = saturate(Progress * 2 - (1 - Lay(cell, Direction).x));
    float2 q = abs((p - floor(p)) - 0.5) * 2;
    return max(q.x, q.y) <= grown && grown > 0 ? To(uv) : From(uv);
}

//# Kaleidoscope Wipe | Wipes | Turning wedges open the new picture
input float Parts = 8 (2 to 24);
input float Twist = 0.5 (-2 to 2);

float4 Draw(float2 uv)
{
    float2 p = (uv - 0.5) * float2(Aspect, 1);
    float a = frac((atan2(p.y, p.x) + Twist * (Progress * 2 + length(p) * 2)) / 6.28318 * floor(Parts));
    float d = abs(a - 0.5) * 2, edge = Ease(Progress) * 1.05;
    return lerp(From(uv), To(uv), smoothstep(edge, edge - 0.05, d));
}

//# Amoeba | Wipes | Round shapes grow together
input float Scale = 3 (1 to 10);
input float Softness = 0.05 (0.001 to 0.5);

float4 Draw(float2 uv)
{
    float n = Noise(uv * float2(Aspect, 1) * Scale + Progress * 0.6) * 0.75 + Noise(uv * float2(Aspect, 1) * Scale * 2.1 + 9 - Progress * 0.4) * 0.25;
    float edge = Progress * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, n));
}

//# Checker | Wipes | The squares of a chess board, in two turns
input choice Direction = Left (Left, Right, Up, Down);
input float Squares = 6 (2 to 20);
input float Softness = 0.15 (0.001 to 1);

float4 Draw(float2 uv)
{
    float2 grid = max(1, floor(float2(floor(Squares) * Aspect, Squares) + 0.5)), cell = floor(uv * grid);
    float second = fmod(cell.x + cell.y, 2) > 0.5 ? 1 : 0;
    float edge = Ease(saturate(Progress * 1.6 - second * 0.6)) * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, 1 - Lay(((uv * grid) - floor(uv * grid)), Direction).x));
}

//# Diamond | Wipes | A diamond that opens, or many small ones
input float Diamonds = 1 (1 to 16);
input float Softness = 0.06 (0.001 to 1);
input bool Inward = false;

float4 Draw(float2 uv)
{
    float rows = floor(Diamonds);
    float2 grid = float2(rows < 1.5 ? 1 : floor(rows * Aspect + 0.5), rows), cell = floor(uv * grid), q = abs(((uv * grid) - floor(uv * grid)) - 0.5) * 2;
    float wide = Aspect * grid.y / grid.x, d = (q.x * wide + q.y) / (wide + 1);
    // Many diamonds start in the middle of the picture, and the ones at the sides follow.
    float wait = length((cell + 0.5) / grid - 0.5) * 0.7;
    if (Inward) { d = 1 - d; wait = 0.5 - wait; }
    float edge = Ease(rows < 1.5 ? Progress : saturate(Progress * 1.5 - wait)) * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, d));
}

//# Rings | Wipes | Ring after ring opens from the middle
input float Count = 8 (2 to 30);
input float Softness = 0.25 (0.001 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);
input bool Inward = false;

float4 Draw(float2 uv)
{
    float2 center = float2(CenterX, CenterY), far = max(center, 1 - center) * float2(Aspect, 1);
    float d = saturate(length((uv - center) * float2(Aspect, 1)) / length(far));
    if (Inward) d = 1 - d;
    // Every ring grows outward from its own inner edge, and the outer rings start later.
    float r = d * floor(Count), i = min(floor(r), floor(Count) - 1);
    float edge = Ease(saturate(Progress * 2 - i / max(floor(Count) - 1, 1))) * (1 + Softness);
    return lerp(From(uv), To(uv), smoothstep(edge, edge - Softness, r - i));
}

//# Clock | Wipes | A hand goes around and uncovers the new picture
input choice Sweep = Clockwise (Clockwise, Counter, Both);
input float StartAngle = 0 (0 to 360);
input float Softness = 0.06 (0.001 to 1);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 p = Turn((uv - float2(CenterX, CenterY)) * float2(Aspect, 1), -StartAngle * PI / 180);
    float a = frac(atan2(p.x, -p.y + 0.000001) / (2 * PI) + 1), edge = lerp(Progress, Ease(Progress), 0.6) * (1 + Softness);
    if (Sweep > 0.5) a = Sweep < 1.5 ? 1 - a : abs(1 - abs(2 * a - 1));
    float t = smoothstep(edge, edge - Softness, a);
    // One soft pixel on the line where the hand starts.
    if (Sweep < 1.5 && p.y < 0)
    {
        float first = smoothstep(edge, edge - Softness, 0), last = smoothstep(edge, edge - Softness, 1);
        t = lerp((first + last) * 0.5, t, saturate(abs(p.x) * Size.y));
    }
    return lerp(From(uv), To(uv), t);
}

//# Blinds | Wipes | Slats open, one a little after the other
input choice Direction = Up (Left, Right, Up, Down);
input float Slats = 9 (2 to 40);
input float Softness = 0.12 (0.001 to 1);
input float Delay = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float x = (1 - Lay(uv, Direction).x) * floor(Slats), i = min(floor(x), floor(Slats) - 1), f = saturate(x - i);
    float t = saturate(Progress * (1 + Delay) - Delay * i / max(floor(Slats) - 1, 1)), edge = Ease(t) * (1 + Softness);
    float4 a = From(uv);
    // A slat that turns away gets darker.
    a.rgb *= 1 - 0.45 * smoothstep(0, 0.6, t) * smoothstep(edge + 0.6, edge, f);
    return lerp(a, To(uv), smoothstep(edge, edge - Softness, f));
}

//# Paint Drag | Wipes | The new one is pulled over the old one like wet paint
input choice Direction = Down (Left, Right, Up, Down);
input float Length = 0.5 (0 to 1);
input float Streaks = 40 (5 to 120);

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction);
    float x = 1 - p.x, along = p.y * (Direction < 1.5 ? 1 : Aspect), edge = Ease(Progress) * 1.02 - 0.02;
    if (x < edge) return To(uv);
    // Wide and thin streaks. Each one gives out at another place, and each color too.
    float n = 0.1 + 0.8 * Noise(float2(along * Streaks * 0.2, 2.5)) + 0.4 * Noise(float2(along * Streaks, 7.5)) + 0.2 * Noise(float2(along * Streaks * 4, 11.5));
    float reach = Length * saturate(sin(Progress * PI)) * n;
    float4 paint = To(Unlay(float2(1 - max(edge, 0.002), p.y), Direction)), old = From(uv);
    float3 k = (x - edge) / max(reach * float3(1.14, 1, 0.86), 0.0001), t = reach < 0.0001 ? 0 : smoothstep(1, 0.45, k);
    float3 clear = lerp(old.aaa, paint.aaa, t);
    return float4(lerp(old.rgb, paint.rgb, t), max(clear.r, max(clear.g, clear.b)));
}

//# Glass Ring | Wipes | A ring of bent light opens the new picture
input float Strength = 0.5 (0 to 1);
input float Width = 0.16 (0.04 to 0.5);
input float CenterX = 0.5 (0 to 1);
input float CenterY = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 center = float2(CenterX, CenterY), wide = float2(Aspect, 1), d = (uv - center) * wide;
    float corner = length(max(center, 1 - center) * wide), r = length(d);
    float ring = lerp(-Width, corner + Width, lerp(Progress, Ease(Progress), 0.5)), g = (r - ring) / Width;
    float glass = pow(saturate(1 - g * g), 2), t = saturate(0.5 - (r - ring) * Size.y * 0.25);
    [branch] if (glass <= 0) return r > ring ? From(uv) : To(uv);
    float2 bend = d / max(r, 0.0001) / wide * glass * sign(g) * Strength * Width * 0.9;
    float3 sum = 0, alpha = 0, all = 0;
    float noise = Hash(uv * Size);
    [unroll] for (int i = 0; i < 7; i++)
    {
        float k = (i + noise) / 7;
        float3 w = saturate(1 - abs(k - float3(0.1, 0.5, 0.9)) * 2) + 0.05;
        float2 at = uv - bend * (0.65 + 0.7 * k);
        float4 c = 0;
        [branch] if (t < 1) c += FromEdge(at) * (1 - t);
        [branch] if (t > 0) c += ToEdge(at) * t;
        sum += c.rgb * w; alpha += c.a * w; all += w;
    }
    float a = max(alpha.r / all.r, max(alpha.g / all.g, alpha.b / all.b));
    // Light on the glass, stronger at the top left.
    float lit = glass * glass * (0.10 + 0.22 * saturate(dot(d / max(r, 0.0001), float2(-0.6, -0.8)))) * saturate(Strength * 2);
    return float4(min(sum / all + lit * a, a), a);
}

//# Random Squares Flip | Objects | Squares turn over one after the other
input float Squares = 7 (2 to 24);

float4 Draw(float2 uv)
{
    float2 grid = float2(Aspect, 1) * floor(Squares), cell = floor(uv * grid), q = ((uv * grid) - floor(uv * grid)) - 0.5;
    float turn = Ease(saturate(Progress * 1.8 - Hash(cell + 0.37) * 0.8)) * PI, wide = abs(cos(turn));
    if (abs(q.x) > wide * 0.5) return 0;
    float2 at = (cell + 0.5 + float2(q.x / max(wide, 0.001), q.y)) / grid;
    float4 c = turn < PI / 2 ? From(at) : To(at);
    return float4(c.rgb * lerp(0.45, 1, wide), c.a);
}

//# Swap | Objects | The two change places
input float Depth = 0.35 (0 to 0.8);

float4 Draw(float2 uv)
{
    float t = Ease(Progress), away = sin(t * PI);
    float2 p = uv - 0.5;
    float4 a = From((p + float2(away * 0.55, 0)) / (1 - Depth * t) + 0.5) * (1 - smoothstep(0.7, 1, t));
    float4 b = To((p - float2(away * 0.55, 0)) / (1 - Depth * (1 - t)) + 0.5) * smoothstep(0, 0.3, t);
    return t < 0.5 ? Over(a, b) : Over(b, a);
}

//# Cube | Objects | Two sides of a cube
input choice Direction = Left (Left, Right, Up, Down);
input float Depth = 0.4 (0 to 1);

float4 Face(float2 p, float2 n, float2 along, float back, bool isNew)
{
    float2 eye = float2(0, -3 - back), ray = float2(p.x, 2);
    float facing = dot(ray, n);
    if (facing > -0.0001) return 0;
    float far = (1 - dot(eye, n)) / facing;
    float2 at = float2(dot(eye + ray * far, along), p.y * far) * 0.5 + 0.5;
    float4 c = isNew ? To(Unlay(at, Direction)) : From(Unlay(at, Direction));
    return float4(c.rgb * lerp(0.35, 1, saturate(-n.y)), c.a);
}
float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction) * 2 - 1;
    float s, c, back = Depth * 2 * sin(Progress * PI);
    sincos(Ease(Progress) * PI / 2, s, c);
    return Over(Face(p, float2(-s, -c), float2(c, -s), back, false), Face(p, float2(c, -s), float2(s, c), back, true));
}

//# Flip | Objects | A card that turns over
input choice Direction = Left (Left, Right, Up, Down);
input float Depth = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction) * 2 - 1;
    float s, c, a = Ease(Progress) * PI;
    sincos(a, s, c);
    float2 along = float2(c, s), n = float2(s, -c), eye = float2(0, -2 - Depth * 2 * sin(a)), ray = float2(p.x, 2);
    float facing = dot(ray, n);
    if (abs(facing) < 0.0001) return 0;
    float far = -dot(eye, n) / facing;
    float2 at = float2(dot(eye + ray * far, along), p.y * far);
    if (far < 0) return 0;
    bool isNew = a > PI / 2;
    if (isNew) at.x = -at.x;
    at = Unlay(at * 0.5 + 0.5, Direction);
    float4 color = isNew ? To(at) : From(at);
    return float4(color.rgb * lerp(0.4, 1, abs(c)), color.a);
}

//# Door | Objects | The old one opens as two doors
input float Depth = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float t = Ease(Progress), s, c;
    float2 p = uv * 2 - 1;
    float side = p.x < 0 ? -1 : 1, x = abs(p.x);
    sincos(t * PI / 2, s, c);
    // The hinge is at the outer edge, and the door turns away from us.
    float far = (2 * c + s) / max(2 * c + x * s, 0.0001), along = 1 - (1 - x * far) / max(c, 0.0001);
    float4 a = 0;
    if (along >= 0 && along <= 1 && t < 0.999) { a = From(float2(side * along, p.y * far) * 0.5 + 0.5); a.rgb *= 1 - 0.6 * t; }
    float4 b = To((uv - 0.5) * lerp(1 + Depth, 1, t) + 0.5) * smoothstep(0, 0.4, Progress);
    return Over(a, b);
}

//# Page Peel | Objects | The old page curls up from a corner
input choice Corner = Bottom right (Bottom right, Bottom left, Top right, Top left);
input float Curl = 130 (30 to 400);
input float Shadow = 0.6 (0 to 1);
input color Back = #E8ECF2;

// How deep a place is inside the page, in heights of the picture.
float Inside(float2 at) { float2 q = 0.5 - abs(at - 0.5); return min(q.x * Aspect, q.y); }
float4 Page(float2 at) { return FromEdge(at) * saturate(Inside(at) * Size.y + 0.5); }
float4 Draw(float2 uv)
{
    float2 corner = float2(Corner < 0.5 || (Corner > 1.5 && Corner < 2.5) ? 1 : 0, Corner < 1.5 ? 1 : 0);
    // The page rolls on a cylinder that lies across the way n. The page is still flat after the line at "crease".
    float2 wide = float2(Aspect, 1), n = normalize((1 - 2 * corner) * float2(Aspect, 1.5));
    float radius = Curl * Unit.y, reach = radius * 1.6 + 0.02, x = dot((uv - corner) * wide, n), end = dot(abs(n), wide);
    float crease = lerp(Progress, Ease(Progress), 0.35) * (end + radius + reach), back = crease - x, turn = asin(saturate(back / radius));
    // Where the page and its shadow are gone, there is nothing more to do.
    [branch] if (back > radius + reach) return To(uv);
    float2 step_ = n / wide;

    // The top layer: over the roll, and then flat on the page with its back to us.
    float far = x > crease ? crease - PI * radius + back : crease - radius * (PI - turn);
    float2 at = uv + step_ * (far - x);
    float seen = saturate((radius - back) * Size.y + 0.5);

    // A page with only words has a clear back, so its shadow must be clear there too.
    float2 from = back > radius ? uv + step_ * (crease - radius * PI / 2 - x) : at;
    float blur = 0.03 + radius * 0.25, shade = smoothstep(-blur, blur, Inside(from)) * Shadow;
    [branch] if (shade > 0) shade *= Soft(from, 40).a;

    float4 c;
    if (back <= 0) { c = From(uv); c.rgb *= 1 - 0.6 * shade; }
    else
    {
        float near = saturate(1 - max(back - radius, 0) / reach);
        c = To(uv);
        c.rgb *= 1 - 0.75 * shade * near * near;
        float4 rise = Page(uv + step_ * (crease - radius * turn - x)) * seen;
        rise.rgb *= 1 - 0.5 * sin(turn);
        c = Over(rise, c);
    }
    float4 top = Page(at) * seen;
    float3 own = top.rgb;
    float lift = x > crease ? 0 : cos(turn), light = x > crease ? 1 : lerp(0.5, 1, smoothstep(0, 0.75, lift));
    float shine = x > crease ? 0 : exp(-(lift - 0.62) * (lift - 0.62) * 25) * 0.25;
    top.rgb = min(lerp(own, Back.rgb * top.a, 0.82) * light + shine * top.a, top.a);
    return Over(top, c);
}

//# Dispersion Blur | Blurs | A blur that parts the colors
input float Radius = 60 (0 to 200);

// The two pictures mix first, so one blur is enough for both. The blur has no picture that is sharp, so a small one takes a part of the sharp ones.
float4 Soften(float2 uv) { return lerp(FromEdge(uv), ToEdge(uv), Ease(Progress)); }
// Soft goes up to 130, so a larger blur is the mean of six.
float4 Both(float2 uv, float radius)
{
    float least = 2.1517 / (Unit.y * Size.y), r = clamp(radius, least, 130), away = sqrt(max(radius * radius - r * r, 0) / 2);
    [branch] if (radius < least) return lerp(lerp(FromEdge(uv), ToEdge(uv), Ease(Progress)), Soft(uv, r), radius * radius / (least * least));
    int count = away < 1 ? 1 : 6;
    float4 sum = 0;
    [loop] for (int i = 0; i < count; i++) sum += Soft(uv + (count > 1 ? float2(cos(i * PI / 3), sin(i * PI / 3)) * away * Unit : 0), r);
    return sum / count;
}

float4 Draw(float2 uv)
{
    float k = sin(Progress * PI) * Radius;
    [branch] if (k * 1.5 <= 130 && k * 0.6 * Unit.y * Size.y >= 2.1517)
    {
        // The three blurs are near each other, so they share the sizes of the small pictures: three or four reads in place of six.
        float3 one = _softAt(k * 1.5), two = _softAt(k), three = _softAt(k * 0.6), low = float3(one.x, two.x, three.x), part = float3(one.z, two.z, three.z), sum = 0, alpha = 0;
        [loop] for (int n = (int)three.x; n <= (int)one.y; n++)
        {
            float3 w = low == n ? 1 - part : low + 1 == n ? part : 0;
            float4 c = _soft(n, uv, 0);
            sum += c.rgb * w;
            alpha += c.a * w;
        }
        return float4(sum, max(alpha.r, max(alpha.g, alpha.b)));
    }
    float4 r = Both(uv, k * 1.5), g = Both(uv, k), b = Both(uv, k * 0.6);
    return float4(r.r, g.g, b.b, max(g.a, max(r.a, b.a)));
}

//# Blur | Blurs | Goes out of focus and comes back
input float Radius = 50 (0 to 200);

// The two pictures mix first, so one blur is enough for both. The blur has no picture that is sharp, so a small one takes a part of the sharp ones.
float4 Soften(float2 uv) { return lerp(FromEdge(uv), ToEdge(uv), Ease(Progress)); }
// Soft goes up to 130, so a larger blur is the mean of six.
float4 Both(float2 uv, float radius)
{
    float least = 2.1517 / (Unit.y * Size.y), r = clamp(radius, least, 130), away = sqrt(max(radius * radius - r * r, 0) / 2);
    [branch] if (radius < least) return lerp(lerp(FromEdge(uv), ToEdge(uv), Ease(Progress)), Soft(uv, r), radius * radius / (least * least));
    int count = away < 1 ? 1 : 6;
    float4 sum = 0;
    [loop] for (int i = 0; i < count; i++) sum += Soft(uv + (count > 1 ? float2(cos(i * PI / 3), sin(i * PI / 3)) * away * Unit : 0), r);
    return sum / count;
}

float4 Draw(float2 uv) { return Both(uv, sin(Progress * PI) * Radius); }

//# Noisy Zoom | Blurs | A fast zoom with grain
input float Strength = 0.35 (0 to 1);

float4 Draw(float2 uv)
{
    float k = sin(Progress * PI) * Strength, t = smoothstep(0.3, 0.7, Progress), n = Hash(uv * Size);
    float4 sum = 0;
    [branch] if (t <= 0) { [unroll] for (int i = 0; i < 14; i++) sum += FromEdge(lerp(uv, 0.5, k * (i + n) / 14)); }
    else [branch] if (t >= 1) { [unroll] for (int i = 0; i < 14; i++) sum += ToEdge(lerp(uv, 0.5, k * (i + n) / 14)); }
    // While both show, each one gives half of the reads.
    else { [unroll] for (int i = 0; i < 7; i++) sum += FromEdge(lerp(uv, 0.5, k * (i + n) / 7)) * (2 - 2 * t) + ToEdge(lerp(uv, 0.5, k * (i + 1 - n) / 7)) * (2 * t); }
    return sum / 14;
}

//# Mosaic | Blurs | Large pixels and back
input float Block = 60 (4 to 200);

float4 Draw(float2 uv)
{
    float size = max(1, Block * sin(Progress * PI));
    float2 cell = size * Unit, at = size < 1.5 ? uv : (floor((uv - 0.5) / cell) + 0.5) * cell + 0.5;
    at = clamp(at, Unit, 1 - Unit);
    return lerp(From(at), To(at), smoothstep(0.35, 0.65, Progress));
}

//# Warp Fade | Blurs | Bends out while the new one comes
input float Strength = 0.5 (0 to 2);

float4 Draw(float2 uv)
{
    float t = Ease(Progress);
    float2 p = uv - 0.5;
    float r = dot(p, p);
    return lerp(FromEdge(0.5 + p * (1 - Strength * t * (1 - r * 1.5))), ToEdge(0.5 + p * (1 - Strength * (1 - t) * (r * 1.5 - 0.4))), t);
}

//# Zoom | Movements | Flies into the old picture and out into the new one
input float Strength = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float t = Ease(Progress);
    float2 a = (uv - 0.5) * (1 - Strength * t) + 0.5, b = (uv - 0.5) * (1 + Strength * (1 - t)) + 0.5;
    return lerp(FromEdge(a), ToEdge(b), t);
}

//# Push | Movements | The new one pushes the old one out
input choice Direction = Left (Left, Right, Up, Down);

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction);
    float x = p.x + Ease(Progress);
    return x < 1 ? From(Unlay(float2(x, p.y), Direction)) : To(Unlay(float2(x - 1, p.y), Direction));
}

//# Move In | Movements | The new one moves over the old one
input choice Direction = Left (Left, Right, Up, Down);

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction);
    float4 b = To(Unlay(float2(p.x - 1 + Ease(Progress), p.y), Direction));
    return Over(b, From(uv) * (1 - smoothstep(0.7, 1, Progress) * (1 - b.a)));
}

//# Reveal | Movements | The old one moves away
input choice Direction = Left (Left, Right, Up, Down);

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction);
    return Over(From(Unlay(float2(p.x + Ease(Progress), p.y), Direction)), To(uv) * smoothstep(0, 0.3, Progress));
}

//# Fly In | Movements | The new one comes from the back
input float Start = 0.2 (0 to 1);

float4 Draw(float2 uv)
{
    float t = Ease(Progress), size = lerp(Start, 1, t);
    float4 b = To((uv - 0.5) / max(size, 0.001) + 0.5) * smoothstep(0, 0.5, Progress);
    return Over(b, From(uv) * (1 - smoothstep(0.4, 1, Progress)));
}

//# Slices | Movements | Strips slide, every second one the other way
input choice Strips = Upright (Upright, Flat);
input float Count = 8 (2 to 30);
input float Delay = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float2 p = Strips < 0.5 ? uv.yx : uv;
    float n = floor(Count), i = min(floor(p.y * n), n - 1), way = fmod(i, 2) > 0.5 ? -1 : 1;
    float t = saturate(Progress * (1 + Delay) - Delay * i / max(n - 1, 1));
    float x = p.x + way * t * t * t * (t * (t * 6 - 15) + 10);
    bool old = x >= 0 && x < 1;
    float2 at = float2(old ? x : x - way, p.y);
    if (Strips < 0.5) at = at.yx;
    return old ? From(at) : To(at);
}

//# Pull Through | Movements | Flies through the old picture, into the new one
input float Strength = 1 (0.2 to 2);
input float Colors = 0.5 (0 to 1);

float After(float p) { return saturate((p - 0.4) / 0.6); }
float NearOld(float p) { return exp(2.4 * Strength * pow(saturate(p), 1.9)); }
float NearNew(float p) { return lerp(1, 0.3, pow(1 - After(p), 3)); }
float4 Draw(float2 uv)
{
    float2 d = uv - 0.5;
    float far = length(d * float2(Aspect, 1)), corner = length(float2(Aspect, 1)) * 0.5, left = 1 - After(Progress);
    // The new picture is in a hole that grows. Glass at the rim bends both pictures.
    float hole = lerp(corner + 0.08, -0.05, pow(left, 2)), g = (far - hole) / 0.11, rim = exp(-g * g) * left * smoothstep(0.4, 0.47, Progress);
    float bulge = 0.5 * Strength * (Progress < 0.4 ? pow(Progress / 0.4, 2) : left * left) * dot(d, d);
    float t = Progress < 0.4 ? 0 : 1 - smoothstep(hole - 0.03, hole + 0.03, far);
    // The time in which the shutter is open. What moves is smeared over it.
    float before = Progress - 0.13 * saturate(sin(Progress * PI)), noise = Hash(uv * Size);
    float2 old = 1 / float2(NearOld(Progress), NearOld(before)), new_ = 1 / float2(NearNew(Progress), NearNew(before));
    float2 e = d * (1 - bulge) * (1 - 0.245 * rim), more = -0.21 * d * (1 - bulge) * rim * Colors;
    float3 sum = 0, alpha = 0, all = 0;
    // The noise moves the reads and not the weights of their colors, so the compiler knows most of the weights.
    [branch] if (t < 1) { [unroll] for (int i = 0; i < 7; i++) { float k = (i + noise) / 7; float4 c = FromEdge(0.5 + (e + more * k) * lerp(old.x, old.y, k)) * (1 - t); float3 w = lerp(1, saturate(1 - abs((i + 0.5) / 7 - float3(0.1, 0.5, 0.9)) * 2) + 0.05, Colors); sum += c.rgb * w; alpha += c.a * w; } }
    [branch] if (t > 0) { [unroll] for (int i = 0; i < 7; i++) { float k = (i + noise) / 7; float4 c = ToEdge(0.5 + (e + more * k) * lerp(new_.x, new_.y, k)) * t; float3 w = lerp(1, saturate(1 - abs((i + 0.5) / 7 - float3(0.1, 0.5, 0.9)) * 2) + 0.05, Colors); sum += c.rgb * w; alpha += c.a * w; } }
    [unroll] for (int j = 0; j < 7; j++) all += lerp(1, saturate(1 - abs((j + 0.5) / 7 - float3(0.1, 0.5, 0.9)) * 2) + 0.05, Colors);
    float a = max(alpha.r / all.r, max(alpha.g / all.g, alpha.b / all.b));
    return float4(min(sum / all * (1 + 0.5 * rim), a), a);
}

//# Whip | Movements | A fast swing of the camera, with a smear
input choice Direction = Left (Left, Right, Up, Down);
input float Smear = 1 (0 to 2);
input float Bend = 0.5 (0 to 1);

float Gone(float p) { p = saturate(p); return p < 0.5 ? 4 * p * p * p : 1 - 4 * (1 - p) * (1 - p) * (1 - p); }
float4 Draw(float2 uv)
{
    float2 q = Lay(uv, Direction);
    float bell = saturate(sin(Progress * PI)), open = 0.09 * Smear * bell, noise = Hash(uv * Size);
    // The middle of the picture runs ahead of its sides.
    float bow = 0.25 * Bend * bell * (sin(PI * q.y) - 0.64);
    float first = q.x + bow + Gone(Progress + open * 0.5), last = q.x + bow + Gone(Progress - open * 0.5);
    float2 at = Unlay(float2(0, q.y), Direction), way = Unlay(float2(1, q.y), Direction) - at;
    float3 sum = 0, alpha = 0, all = 0;
    [unroll] for (int i = 0; i < 10; i++)
    {
        float x = lerp(first, last, (i + noise) / 10);
        // The noise moves the reads and not their weights, so the compiler knows the weights.
        float3 w = saturate(1 - abs((i + 0.5) / 10 - float3(0.2, 0.5, 0.8)) * 1.6) + 0.3;
        float4 c;
        [branch] if (x < 1) c = FromEdge(at + way * x); else c = ToEdge(at + way * (x - 1));
        sum += c.rgb * w; alpha += c.a * w; all += w;
    }
    float a = max(alpha.r / all.r, max(alpha.g / all.g, alpha.b / all.b));
    return float4(min(sum / all, a), a);
}

//# Glitch | Retro | Blocks jump and go over, one by one
input float Amount = 1 (0 to 1.5);
input float Blocks = 6 (3 to 16);
input float Colors = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    // The fault changes ten times in one transition, not on each frame, so a slow one is calm.
    float beat = floor(Progress * 10), bell = pow(saturate(sin(Progress * PI)), 1.5), rows = floor(Blocks);
    float band = floor(uv.y * lerp(8, 22, Hash(float2(beat, 3.1))));
    float2 q = uv;
    q.x += (Hash(float2(band, beat + 0.5)) - 0.5) * step(0.6, Hash(float2(band + 7, beat + 1.5))) * 0.2 * Amount * bell;
    float2 grid = float2(floor(rows * Aspect * 0.8 + 0.5), rows);
    if (Hash(floor(q * grid) + 11.3) > 0.5) grid *= 4;
    float2 cell = floor(q * grid), id = cell + grid.y * 3.17;
    float when = lerp(0.15, 0.85, Hash(id + 0.37)), near = 1 - smoothstep(0, 0.14, abs(Progress - when));
    float2 at = q;
    at.x += (Hash(id + beat * 0.13) - 0.5) * 0.16 * Amount * max(near * saturate(bell * 4), 0.6 * bell * step(0.85, Hash(id + beat * 0.7)));
    // A block that has lost its lines shows only one of them.
    if (Hash(id * 2.3 + beat) > 0.94) at.y = lerp(at.y, (cell.y + 0.5) / grid.y, saturate(Amount * 4) * smoothstep(0, 0.3, near));
    float2 split = float2((0.003 + 0.022 * near) * bell * Amount * Colors * 2, 0);
    float4 r, g, b;
    [branch] if (Progress > when) { r = ToEdge(at + split); g = ToEdge(at); b = ToEdge(at - split); }
    else { r = FromEdge(at + split); g = FromEdge(at); b = FromEdge(at - split); }
    float a = max(g.a, max(r.a, b.a));
    float3 c = float3(r.r, g.g, b.b) * (1 + 0.5 * near * Amount * step(0.75, Hash(id + beat + 0.7)));
    return float4(min(c, a), a);
}

//# Roll | Retro | The picture slips away like on an old TV
input choice Direction = Down (Down, Up);
input float Lean = 0.5 (0 to 1);
input float Bar = 0.08 (0 to 0.25);

float Rolled(float p)
{
    p = saturate(p);
    float after = saturate(p * 2 - 1);
    // It runs a little too far, and comes back.
    return (p < 0.5 ? 0.5 * pow(2 * p, 2.4) : 1 - 0.5 * pow(2 - 2 * p, 2.4)) + 0.03 * sin(2 * PI * after) * (1 - after);
}
float4 Draw(float2 uv)
{
    float y = Direction < 0.5 ? uv.y : 1 - uv.y, bell = saturate(sin(Progress * PI));
    // The bar is black only between pictures that fill the screen. Words alone have a clear bar.
    float full = lerp(min(From(0.01).a, From(0.99).a), min(To(0.01).a, To(0.99).a), Progress);
    float4 sum = 0;
    float noise = Hash(uv * Size), now = Rolled(Progress), before = Rolled(Progress - 0.025 * bell);
    [unroll] for (int i = 0; i < 6; i++)
    {
        float v = y - lerp(now, before, (i + noise) / 6) * (1 + Bar), low = v + Bar + 1;
        float x = uv.x + Lean * 0.12 * exp(-abs(v + Bar * 0.5) / 0.07) * bell * (v > -Bar * 0.5 ? 1 : -1);
        float4 c = float4(0.015, 0.015, 0.02, 1) * full;
        [branch] if (v >= 0) c = FromEdge(float2(x, Direction < 0.5 ? v : 1 - v));
        else { [branch] if (v < -Bar && low >= 0) c = ToEdge(float2(x, Direction < 0.5 ? low : 1 - low)); }
        sum += c;
    }
    return sum / 6;
}

//# Scan | Retro | A bright line writes the new picture from the top
input choice Direction = Down (Left, Right, Up, Down);
input color Light = #D9FFF2;
input float Shake = 0.5 (0 to 1);

float4 Draw(float2 uv)
{
    float2 p = Lay(uv, Direction);
    float x = 1 - p.x, t = lerp(Progress, Ease(Progress), 0.6), line_ = lerp(-0.02, 1.2, t), d = line_ - x;
    float fresh = d > 0 ? pow(saturate(1 - d / 0.18), 2) : 0, row = floor(x * 270);
    float4 c;
    if (d > 0)
    {
        c = ToEdge(Unlay(float2(p.x, p.y + (Hash(float2(row, floor(Progress * 24) + 0.5)) - 0.5) * 0.12 * fresh * fresh * Shake), Direction));
        c.rgb *= 1 + 0.4 * fresh;
    }
    else { c = From(uv); c.rgb *= 1 - 0.55 * smoothstep(0, 0.8, t); }
    // The light lies on the pictures only, so that clear places stay clear.
    float lit = pow(saturate(1 - abs(d - 0.002) / 0.018), 3) + 0.25 * fresh * fresh * fresh;
    float on = max(c.a, max(From(uv).a, To(uv).a) * saturate(lit));
    return float4(min(c.rgb + Light.rgb * lit * on, on), on);
}

//# TV Power | Retro | An old TV goes off and on again with the new picture
input color Light = #DCEBFF;
input float Glow = 0.6 (0 to 1);
input float Height = 0.5 (0.1 to 0.9);

float4 Draw(float2 uv)
{
    // First the picture goes flat to a line, then the line goes to a dot. The new picture comes the same way back.
    bool isNew = Progress > 0.5;
    float k = isNew ? saturate(2 - Progress * 2) : saturate(Progress * 2);
    float flat_ = saturate(k / 0.78), thin = saturate((k - 0.7) / 0.26);
    float high = lerp(1, 0.006, isNew ? flat_ * flat_ * (3 - 2 * flat_) : 1 - pow(1 - flat_, 2.2) * (1 + 1.2 * flat_)), wide = lerp(1, 0.008, thin * thin * (3 - 2 * thin));
    // The new picture opens a little too far.
    if (isNew) high += 0.05 * saturate(sin(saturate((Progress - 0.7) / 0.3) * PI));
    float2 size = float2(wide, high), mid = float2(0.5, lerp(Height, 0.5, saturate(high))), d = uv - mid, at = 0.5 + d / size;
    float hot = 1 - saturate(high), full = isNew ? min(To(0.01).a, To(0.99).a) : min(From(0.01).a, From(0.99).a);
    float2 out_ = max(abs(d) - size * 0.5, 0) / Unit;
    float seen = saturate(1 - max(out_.x, out_.y) / 2) * smoothstep(1, 0.96, k);
    float4 c = 0;
    [branch] if (seen > 0) { [branch] if (isNew) c = SoftTo(at, 40 * hot * hot) * seen; else c = Soft(at, 40 * hot * hot) * seen; }
    c.rgb = min(lerp(c.rgb * (1 + 1.2 * hot), Light.rgb * c.a, 0.75 * hot * hot), c.a);
    // The tube is black only for pictures that fill the screen. Words alone stay on a clear place.
    c = Over(c, float4(0.012, 0.012, 0.016, 1) * full);
    float halo = Glow * pow(hot, 8) * smoothstep(1, 0.95, k), away = length(out_);
    halo *= 0.9 * exp(-away / 12) + 0.4 * exp(-away / 60);
    return Over(float4(Light.rgb, 1) * saturate(halo), c);
}

//# Static Cut | Retro | Lost in the noise of an empty channel
input float Strength = 1 (0 to 1);
input float Flash = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float k = 1 - abs(Progress * 2 - 1), beat = fmod(floor(Time * 24), 509);
    float row = floor(uv.y / Unit.y / 3), seed = row * 1.37 + beat * 3.9;
    uv.x += (Hash(float2(row, beat + 0.3)) - 0.5) * 0.03 * k * k;
    float4 c = Progress < 0.5 ? FromEdge(uv) : ToEdge(uv);
    c.rgb = min(c.rgb * (1 + (Progress < 0.5 ? 0.3 : 1.5) * k * k * k * Flash), c.a);
    // Every line has its own short dashes.
    float x = uv.x / Unit.x / 7 + Hash(float2(seed, 1.7)) * 53, i = floor(x), f = (x - floor(x));
    float v = smoothstep(0.2, 0.86, lerp(Hash(float2(i, seed)), Hash(float2(i + 1, seed)), f * f * (3 - 2 * f)));
    v = v * v * (0.8 + 0.2 * sin(uv.y * 8 + beat * 0.09)) * 0.75;
    return float4(lerp(c.rgb, float3(0.93, 0.97, 1) * v * c.a, pow(k, 1.6) * Strength), c.a);
}

//# Tape Cut | Retro | A worn tape tears and finds the new picture
input float Tearing = 1 (0 to 1.5);
input float Snow = 0.5 (0 to 1);
input float Flash = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    bool isNew = Progress > 0.5;
    float k = 1 - abs(Progress * 2 - 1), hit = (isNew ? k * sqrt(k) : k * k), beat = fmod(floor(Time * 24), 509), row = floor(uv.y / Unit.y / 3);
    // Bands of lines are pulled to the side, and one torn band climbs up the picture.
    float band = 0;
    for (int i = 0; i < 3; i++)
    {
        float3 h = Hash3(float2(beat + 0.5, i * 7.7 + 1.3));
        band += smoothstep(0.03 + 0.08 * h.y, 0, abs(uv.y - h.x)) * (h.z - 0.35);
    }
    float torn = 0.04 + 0.12 * hit, from = uv.y - frac(0.95 - Progress * 0.8), climb = smoothstep(torn, torn * 0.3, abs(from)) * saturate(hit * 3);
    float jump = Hash(float2(row, beat + 0.3)) - 0.5, x = uv.x + Tearing * hit * (band * 0.3 + jump * 0.012 + climb * (0.07 * jump + 0.07 * sin(from / torn * 3)));
    // The first lines of the new picture still lean.
    if (isNew) x += Tearing * 0.16 * hit * exp(-uv.y * 9);
    float4 c[5];
    [unroll] for (int j = 0; j < 5; j++)
    {
        float2 at = float2(x - (j - 1.6) * 0.007 * hit, uv.y);
        [branch] if (isNew) c[j] = ToEdge(at); else c[j] = FromEdge(at);
    }
    // Color is less sharp than light on a tape, and it comes late.
    float4 all = (c[0] + c[1] + c[2] + c[3] + c[4]) / 5, sharp = lerp(c[1], c[2], 0.6);
    float3 late = float3(c[0].r + c[1].r, c[1].g + c[2].g, c[3].b + c[4].b) * 0.5;
    float a = lerp(sharp.a, max(sharp.a, all.a), saturate(hit * 4));
    float3 rgb = lerp(sharp.rgb, late + Luma(sharp.rgb) - Luma(late), saturate(hit * 4));
    rgb *= isNew ? 1 + 1.2 * k * k * k * Flash : 1 - 0.25 * hit;
    // Snow in short streaks, most of all in the torn band.
    float streak = Hash(float2(floor(uv.x / Unit.x / 16 + jump * 9), row + beat * 3.7));
    rgb = lerp(rgb, a * float3(0.9, 0.93, 1), smoothstep(1 - 0.35 * (0.25 + climb + abs(band)) * hit, 1.02, streak) * Snow * 1.6 * saturate(hit * 4));
    return float4(clamp(rgb, 0, a), a);
}
