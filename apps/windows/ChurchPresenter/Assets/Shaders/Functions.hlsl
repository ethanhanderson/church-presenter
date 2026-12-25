// The functions that every shader can call. "//# Name | note" starts each one. The compiler gets only the ones that a shader calls.
// The note is a line of the help. A function without a note is a part of others.
// Write f = p - floor(p) and not frac(p) with floor(p): on the edge of a cell the two can round to different sides, which shows as a thin line.
// The noise and cell functions follow the ideas of Shaders by Shader Effects Inc. (MIT). See THIRD-PARTY-NOTICES.md.

//# _soft
// Four reads that give a smooth curve (a cubic B-spline) between the pixels of one level, so a small picture does not show its pixels.
float4 _soft(int n, float2 uv, float second)
{
    float4 box = _level[n];
    float2 p = saturate(uv) * box.zw - 0.5, i = floor(p), f = p - i, f2 = f * f, f3 = f2 * f;
    float2 w0 = (1 - f) * (1 - f) * (1 - f) / 6, w1 = (4 - 6 * f2 + 3 * f3) / 6, w3 = f3 / 6, w2 = 1 - w0 - w1 - w3;
    float2 a = w0 + w1, b = w2 + w3, low = 0.5, high = box.zw - 0.5;
    float2 pa = clamp(i - 0.5 + w1 / a, low, high) + box.xy, pb = clamp(i + 1.5 + w3 / b, low, high) + box.xy;
    if (second > 0.5) return (_read3(pa) * a.x + _read3(float2(pb.x, pa.y)) * b.x) * a.y + (_read3(float2(pa.x, pb.y)) * a.x + _read3(pb) * b.x) * b.y;
    return (_read2(pa) * a.x + _read2(float2(pb.x, pa.y)) * b.x) * a.y + (_read2(float2(pa.x, pb.y)) * a.x + _read2(pb) * b.x) * b.y;
}
// The two levels around a radius, and the share of the larger one, so that the width of the blur is right between them too.
float3 _softAt(float radius)
{
    float s = max(radius, 0) * 0.6 * Unit.y * Size.y, v = s * s / 0.4167, n = clamp(floor(0.5 * log2(max(v, 4))), 1, 6), low = pow(4, n);
    return v < 4 ? float3(-1, 0, v / 4) : float3(n - 1, n, saturate((v - low) / (low * 3)));
}

//# Soft | Soft(uv, radius): the picture with a blur, in pixels of a 1080-line picture, from 0 to 130. It costs 8 reads for every radius.
float4 Soft(float2 uv, float radius)
{
    float3 at = _softAt(radius);
    if (at.x < 0) return lerp(PictureEdge(uv), _soft(0, uv, 0), at.z);
    return lerp(_soft((int)at.x, uv, 0), _soft((int)at.y, uv, 0), at.z);
}

//# SoftTo | SoftTo(uv, radius): the same for the new picture of a transition.
float4 SoftTo(float2 uv, float radius)
{
    float3 at = _softAt(radius);
    if (at.x < 0) return lerp(ToEdge(uv), _soft(0, uv, 1), at.z);
    return lerp(_soft((int)at.x, uv, 1), _soft((int)at.y, uv, 1), at.z);
}

//# Before | Before(uv): what this shader made for the frame before. It is clear at the start.
float4 Before(float2 uv) { return any(uv != saturate(uv)) ? float4(0, 0, 0, 0) : _read4(clamp(uv * Size, 0.5, Size - 0.5)); }

//# Kept | Kept(seconds): the part of Before to keep, from 0 to 1, when half of it must go in this time. Use it, and not a fixed number, because outputs have different speeds.
float Kept(float seconds) { return exp2(-min(_passed, 100) / max(seconds, 0.001)); }

//# Hash2 | Hash2(p): two random numbers from 0 to 1 for a place.
float2 Hash2(float2 p) { float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }

//# Hash3 | Hash3(p): three random numbers from 0 to 1 for a place.
float3 Hash3(float2 p) { float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yxz + 33.33); return frac((q.xxy + q.yzz) * q.zyx); }

//# Noise3 | Noise3(float3 p): soft noise from 0 to 1 that changes in place when p.z moves.
float Noise3(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3 - 2 * f);
    float2 a = i.xy + i.z * 37, b = a + 37;
    float x = lerp(lerp(Hash(a), Hash(a + float2(1, 0)), f.x), lerp(Hash(a + float2(0, 1)), Hash(a + float2(1, 1)), f.x), f.y);
    float y = lerp(lerp(Hash(b), Hash(b + float2(1, 0)), f.x), lerp(Hash(b + float2(0, 1)), Hash(b + float2(1, 1)), f.x), f.y);
    return lerp(x, y, f.z);
}

//# Fbm3 | Fbm3(float3 p): four sizes of Noise3 together, from 0 to 1.
float Fbm3(float3 p) { float v = 0, a = 0.5; for (int i = 0; i < 4; i++) { v += a * Noise3(p); p.xy = Turn(p.xy, 0.6) * 2.03 + 11.7; p.z *= 1.4; a *= 0.5; } return v / 0.9375; }

//# Waves | Waves(p): smooth noise from -1 to 1 with no visible squares (gradient noise).
float Waves(float2 p)
{
    float2 i = floor(p), f = p - i, u = f * f * f * (f * (f * 6 - 15) + 10);
    float2 a = Hash2(i) * 2 - 1, b = Hash2(i + float2(1, 0)) * 2 - 1, c = Hash2(i + float2(0, 1)) * 2 - 1, d = Hash2(i + 1) * 2 - 1;
    return 1.4 * lerp(lerp(dot(a, f), dot(b, f - float2(1, 0)), u.x), lerp(dot(c, f - float2(0, 1)), dot(d, f - 1), u.x), u.y);
}

//# Spin | Spin(angle): the turn for Flow and Flow3, for example Spin(Time * 0.3).
float2 Spin(float a) { return float2(cos(a), sin(a)); }

//# Flow | Flow(p, Spin(angle)): smooth noise from -1 to 1 that changes in place when the angle grows. It stays good when Time is large.
float Flow(float2 p, float2 spin)
{
    float2 i = floor(p), f = p - i, u = f * f * f * (f * (f * 6 - 15) + 10);
    // Neighbors turn in opposite ways, like the squares of a chess board. The random numbers are the FAST32 hash of Brian Sharpe.
    float4 q = i.xyxy + float4(0, 0, 1, 1), s = spin.y * (frac((i.x + i.y) * 0.5) < 0.25 ? 1 : -1) * float4(1, -1, -1, 1);
    q = q - floor(q / 71) * 71 + float4(26, 161, 26, 161);
    q *= q;
    q = q.xzxz * q.yyww;
    float4 x = frac(q / 951.135664) * 2 - 1, y = frac(q / 642.949883) * 2 - 1;
    q = (x * spin.x - y * s) * (f.x - float4(0, 1, 0, 1)) + (x * s + y * spin.x) * (f.y - float4(0, 0, 1, 1));
    float2 m = lerp(q.xz, q.yw, u.x);
    return 1.7 * lerp(m.x, m.y, u.y);
}

//# Flow3 | Flow3(p, Spin(angle)): the same noise in x and its slope in yz, for light on a surface.
float3 Flow3(float2 p, float2 spin)
{
    float2 i = floor(p), f = p - i, u = f * f * f * (f * (f * 6 - 15) + 10), v = 30 * f * f * (f * (f - 2) + 1);
    float4 q = i.xyxy + float4(0, 0, 1, 1), s = spin.y * (frac((i.x + i.y) * 0.5) < 0.25 ? 1 : -1) * float4(1, -1, -1, 1);
    q = q - floor(q / 71) * 71 + float4(26, 161, 26, 161);
    q *= q;
    q = q.xzxz * q.yyww;
    float4 x = frac(q / 951.135664) * 2 - 1, y = frac(q / 642.949883) * 2 - 1;
    float4 gx = x * spin.x - y * s, gy = x * s + y * spin.x;
    q = gx * (f.x - float4(0, 1, 0, 1)) + gy * (f.y - float4(0, 0, 1, 1));
    float4 w = float4((1 - u.x) * (1 - u.y), u.x * (1 - u.y), (1 - u.x) * u.y, u.x * u.y);
    float bend = q.x - q.y - q.z + q.w;
    return 1.7 * float3(dot(q, w), float2(dot(gx, w), dot(gy, w)) + v * (float2(q.y, q.z) - q.x + u.yx * bend));
}

//# Mix3 | Mix3(t, a, b, c): goes from color a over b to c with no visible bend in the middle.
float3 Mix3(float k, float3 a, float3 b, float3 c)
{
    float3 w = float3((1 - k) * (1 - k), 3 * k * (1 - k), k * k);
    return sqrt((a * a * w.x + b * b * w.y + c * c * w.z) / (w.x + w.y + w.z));
}

//# Stroke | Stroke(d, width): a line where d is 0. A line that is thinner than a pixel gets weaker, not wider.
float Stroke(float d, float w) { return Cover(d - w * 0.5) - Cover(d + w * 0.5); }

//# Room | Room(uv): 1 inside the texture of the object and 0 at its edge, so that added light does not stop at a hard edge.
float Room(float2 uv)
{
    float2 low = smoothstep(0, 1, uv / max(Box.xy, 0.0001)), high = smoothstep(0, 1, (1 - uv) / max(1 - Box.zw, 0.0001));
    low = Box.xy < 0.002 ? 1 : low;
    high = Box.zw > 0.998 ? 1 : high;
    float left = low.x * low.y * high.x * high.y;
    return left * left;
}

//# Cells | Cells(p, move): x is the distance to the nearest of many points, y the one to the next, z a random number of that cell. move from 0 to 1 lets the points walk with the time that you add to it.
float3 Cells(float2 p, float move)
{
    float2 i = floor(p), f = p - i;
    float3 best = float3(8, 8, 0);
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y), h = Hash2(i + g), at = g + 0.5 + 0.45 * sin(move + 6.2832 * h) - f;
            float d = dot(at, at);
            if (d < best.x) best = float3(d, best.x, h.x); else if (d < best.y) best.y = d;
        }
    return float3(sqrt(best.xy), best.z);
}

//# Ramp | Ramp(t, a, b, c): goes from color a over b to c while t goes from 0 to 1.
float3 Ramp(float t, float3 a, float3 b, float3 c) { return t < 0.5 ? lerp(a, b, saturate(t * 2)) : lerp(b, c, saturate(t * 2 - 1)); }

//# Rainbow | Rainbow(t): the full color of a place in the color wheel. t = 1 is the start again.
float3 Rainbow(float t) { return saturate(abs(frac(t + float3(0, 0.6667, 0.3333)) * 6 - 3) - 1); }

//# Unband | Unband(rgb, uv): adds noise that nobody sees, so a slow change of color has no steps.
float3 Unband(float3 c, float2 uv) { return c + (Hash(uv * Size + frac(Time) * 61) - 0.5) / 160; }

//# Cover | Cover(d): 1 inside an edge and 0 outside, one pixel soft. d is a distance as Shape gives it.
float Cover(float d) { return saturate(0.5 - d * Unit.y * Size.y); }

//# _form
// The forms in a square from -1 to 1. The number of a form is its place in the list ShapeForms of the app.
float _part(float2 p, float2 a, float2 b) { float2 q = p - a, e = b - a; return length(q - e * saturate(dot(q, e) / dot(e, e))); }
float _polygon(float2 p, float n) { float h = PI / n, a = atan2(p.x, -p.y), r = length(p); a = (frac(a / (2 * h) + 0.5) - 0.5) * 2 * h; float2 q = float2(abs(sin(a)), cos(a)) * r; float k = cos(h); return q.y > k && q.x > sin(h) ? length(q - float2(sin(h), k)) : q.y - k; }
float _star(float2 p, float n, float deep)
{
    float h = PI / n, a = atan2(p.x, -p.y), r = length(p);
    a = abs((frac(a / (2 * h) + 0.5) - 0.5) * 2 * h);
    float2 q = float2(sin(a), cos(a)) * r, inner = float2(sin(h), cos(h)) * lerp(0.9 * cos(h), 0.15, deep), e = inner - float2(0, 1), w = q - float2(0, 1);
    return length(w - e * saturate(dot(w, e) / dot(e, e))) * (e.x * w.y - e.y * w.x > 0 ? 1 : -1);
}
float _form(float2 p)
{
    float n = floor(_shape.x + 0.5), points = max(3, floor(_shape.y + 0.5)), k = _shape.z, d;
    float2 q = float2(abs(p.x), p.y);
    [branch] if (n < 1.5) d = length(p) - 1;
    else if (n < 2.5) d = _polygon(p, points);
    else if (n < 3.5) d = _star(p, points, k);
    else if (n < 4.5) { float r = length(p), a = atan2(p.x, -p.y); d = (r - (1 - 0.45 * k * (0.5 - 0.5 * cos(a * points)))) * 0.7; }
    else if (n < 5.5)
    {
        float2 h = float2(q.x, 0.9 - p.y) * 0.62;
        d = h.y + h.x > 1 ? length(h - float2(0.25, 0.75)) - 0.35355 : sqrt(min(dot(h - float2(0, 1), h - float2(0, 1)), dot(h - 0.5 * max(h.x + h.y, 0), h - 0.5 * max(h.x + h.y, 0)))) * sign(h.x - h.y);
        d /= 0.62;
    }
    else if (n < 6.5)
    {
        float r1 = 0.62, far = 1.38, s = r1 / far, c = sqrt(1 - s * s);
        float2 h = float2(q.x, 0.38 - p.y);
        d = dot(h, float2(-s, c)) < 0 ? length(h) - r1 : dot(h, float2(c, s)) - r1;
        if (dot(h - float2(0, far), float2(-s, c)) > 0) d = length(h - float2(0, far));
    }
    else if (n < 7.5) { float shift = lerp(0.85, 0.12, k); d = max(length(p) - 1, 0.92 - length(p - float2(shift, 0))); }
    else if (n < 8.5) { float w = lerp(0.04, 0.48, k); d = abs(length(p) - 1 + w) - w; }
    else if (n < 9.5)
    {
        float half_ = PI * lerp(0.08, 0.98, k), a = abs(atan2(p.x, -p.y));
        float2 e = float2(sin(half_), cos(half_)), h = float2(q.x, -p.y);
        float side = _part(h, 0, e);
        d = a < half_ ? max(length(p) - 1, -side) : side;
    }
    else if (n < 10.5) { float w = lerp(0.08, 0.7, k); float2 a = q - float2(1, w), b = float2(q.x, abs(p.y)) - float2(w, 1); a.y = abs(p.y) - w; d = min(length(max(a, 0)) + min(max(a.x, a.y), 0), length(max(b, 0)) + min(max(b.x, b.y), 0)); }
    else if (n < 11.5)
    {
        float top = 1 - k * 0.95;
        float2 a = float2(top, -1), b = float2(1, 1), e = b - a, w = q - a;
        float side = (w.x * e.y - w.y * e.x) / length(e);
        d = max(abs(p.y) - 1, side);
        if (side > 0 && abs(p.y) < 1) d = _part(q, a, b);
    }
    else if (n < 12.5) { float lean = k * 0.9; float2 h = float2(p.x + p.y * lean, p.y); d = max(abs(p.y) - 1, (abs(h.x) - (1 - lean)) / sqrt(1 + lean * lean)); }
    else { float r = lerp(3, 1.02, k), o = sqrt(max(r * r - 1, 0)), wide = r - o; float2 h = float2(q.x * wide, abs(p.y)); d = (h.y - 1) * o > h.x ? length(h - float2(0, 1)) : length(h + float2(o, 0)) - r; d /= wide; }
    return d;
}

//# Shape | Shape(uv): x is how far the edge of the shape is, in pixels of a 1080-line picture, less than 0 inside. yz is the way out of the shape. It knows the form, the corners and the turn of the object.
float3 Shape(float2 uv)
{
    float2 half_ = (Box.zw - Box.xy) * 0.5 / Unit, p = (uv - (Box.xy + Box.zw) * 0.5) / Unit;
    p = Turn(p, -_angle);
    float round = min(_shape.w, min(half_.x, half_.y));
    float2 way;
    float d;
    [branch] if (_shape.x < 0.5)
    {
        float2 q = abs(p) - half_ + round, o = max(q, 0);
        d = length(o) + min(max(q.x, q.y), 0) - round;
        way = max(q.x, q.y) > 0 ? o / max(length(o), 0.0001) : q.x > q.y ? float2(1, 0) : float2(0, 1);
        // Along the middle lines of a box the way out jumps from one side to another. A soft change looks like a real lens.
        float mix = smoothstep(-0.35, 0.35, (q.x - q.y) / min(half_.x, half_.y));
        if (max(q.x, q.y) <= 0) way = normalize(float2(mix, 1 - mix) + 0.0001);
        way *= float2(p.x < 0 ? -1 : 1, p.y < 0 ? -1 : 1);
    }
    else
    {
        // A form that is not as wide as it is high: the distance in the square and its slope give the distance in pixels.
        float2 inner = max(half_ - round, 1), q = p / inner;
        const float e = 0.004;
        float2 slope = 0;
        d = 0;
        [loop] for (int i = 0; i < 3; i++)
        {
            float at = _form(q + (i == 1 ? float2(e, 0) : i == 2 ? float2(0, e) : float2(0, 0)));
            if (i == 0) d = at; else if (i == 1) slope.x = at - d; else slope.y = at - d;
        }
        slope /= e * inner;
        float steep = max(length(slope), 0.0001);
        way = slope / steep;
        d = d / max(steep, 0.6 / max(inner.x, inner.y)) - round;
    }
    return float3(d, Turn(way, _angle));
}

//# InShape | InShape(uv): the place in the shape, from -1 to 1 along its own sides, also when it is turned.
float2 InShape(float2 uv) { return Turn((uv - (Box.xy + Box.zw) * 0.5) / Unit, -_angle) / ((Box.zw - Box.xy) * 0.5 / Unit); }

//# ShapeSize | ShapeSize(): half the width and half the height of the shape, in pixels of a 1080-line picture.
float2 ShapeSize() { return (Box.zw - Box.xy) * 0.5 / Unit; }
