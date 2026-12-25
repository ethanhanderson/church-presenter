// The transitions of the app. A line "//# Name | Category | note" starts each one. Progress 0 is the old picture and 1 is the new one.

//# Dissolve | Dissolves | One picture goes over into the other
float4 Draw(float2 uv) { return lerp(From(uv), To(uv), Progress); }

//# Fade | Dissolves | The old one goes, then the new one comes
float4 Draw(float2 uv) { return From(uv) * saturate(1 - Progress * 2) + To(uv) * saturate(Progress * 2 - 1); }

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
    float2 q = abs(frac(p) - 0.5) * 2;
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

//# Random Squares Flip | Objects | Squares turn over one after the other
input float Squares = 7 (2 to 24);

float4 Draw(float2 uv)
{
    float2 grid = float2(Aspect, 1) * floor(Squares), cell = floor(uv * grid), q = frac(uv * grid) - 0.5;
    float turn = Ease(saturate(Progress * 1.8 - Hash(cell + 0.37) * 0.8)) * PI, wide = abs(cos(turn));
    if (abs(q.x) > wide * 0.5) return 0;
    float2 at = (cell + 0.5 + float2(q.x / max(wide, 0.001), q.y)) / grid;
    float4 c = turn < PI / 2 ? From(at) : To(at);
    return float4(c.rgb * lerp(0.45, 1, wide), c.a);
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

//# Dispersion Blur | Blurs | A blur that parts the colors
input float Radius = 60 (0 to 200);

float4 Draw(float2 uv)
{
    float k = sin(Progress * PI) * Radius, t = Ease(Progress);
    float4 sum = 0;
    for (int i = 0; i < 24; i++)
    {
        float r = sqrt((i + 0.5) / 24), a = i * 2.39996;
        float2 d = float2(cos(a), sin(a)) * r * k * Unit;
        float4 g = lerp(FromEdge(uv + d), ToEdge(uv + d), t), m = lerp(FromEdge(uv + d * 1.5), ToEdge(uv + d * 1.5), t);
        float4 n = lerp(FromEdge(uv + d * 0.6), ToEdge(uv + d * 0.6), t);
        sum += float4(m.r, g.g, n.b, max(g.a, max(m.a, n.a)));
    }
    return sum / 24;
}

//# Blur | Blurs | Goes out of focus and comes back
input float Radius = 50 (0 to 200);

float4 Draw(float2 uv)
{
    float k = sin(Progress * PI) * Radius, t = Ease(Progress);
    float4 sum = 0;
    for (int i = 0; i < 40; i++)
    {
        float2 d = float2(cos(i * 2.39996), sin(i * 2.39996)) * sqrt((i + 0.5) / 40) * k * Unit;
        sum += lerp(FromEdge(uv + d), ToEdge(uv + d), t);
    }
    return sum / 40;
}

//# Zoom | Movements | Flies into the old picture and out into the new one
input float Strength = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float t = Ease(Progress);
    float2 a = (uv - 0.5) * (1 - Strength * t) + 0.5, b = (uv - 0.5) * (1 + Strength * (1 - t)) + 0.5;
    return lerp(FromEdge(a), ToEdge(b), t);
}

//# Noisy Zoom | Blurs | A fast zoom with grain
input float Strength = 0.35 (0 to 1);

float4 Draw(float2 uv)
{
    float k = sin(Progress * PI) * Strength, t = smoothstep(0.3, 0.7, Progress), n = Hash(uv * Size);
    float4 sum = 0;
    for (int i = 0; i < 20; i++)
    {
        float2 p = lerp(uv, 0.5, k * (i + n) / 20);
        sum += lerp(FromEdge(p), ToEdge(p), t);
    }
    return sum / 20;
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
