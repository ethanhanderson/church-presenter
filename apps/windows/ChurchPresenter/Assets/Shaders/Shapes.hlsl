// What a shape on a slide can be made of. A line "//# Name | Category | note" starts each one. Category is a group in the gallery.
// Shape(uv) gives the distance to the edge, so one text of code works for every form, at every size, with no texture for the form.
// The ideas come from the shape effects of Shaders by Shader Effects Inc. (MIT). See THIRD-PARTY-NOTICES.md.

//# Glass | Glass | Clear glass that bends what is behind it
input float Refraction = 1 (0 to 2);
input float Depth = 70 (5 to 300);
input float Blur = 0 (0 to 60);
input float Zoom = 1 (0.5 to 2);
input float Fringe = 0.4 (0 to 1);
input float Highlight = 0.6 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input float Rim = 0.25 (0 to 1);
input color Tint = #FFFFFF;
input float TintAmount = 0.06 (0 to 1);
input float Shadow = 0.35 (0 to 1);

float3 Behind(float2 uv) { return Blur > 0.5 ? Soft(uv, Blur).rgb : PictureEdge(uv).rgb; }
float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    float2 size = ShapeSize(), middle = (Box.xy + Box.zw) * 0.5;
    float inside = Cover(edge.x);
    // The shadow is soft because the distance goes on outside the shape.
    float shade = Shadow * 0.55 * exp(-max(Shape(uv - float2(0, 10) * Unit).x, 0) / 22) * (1 - inside);
    if (inside <= 0) return float4(0, 0, 0, shade);
    // The slope of a round edge: steep at the edge, flat from Depth on.
    float t = saturate(1 + edge.x / min(Depth, min(size.x, size.y))), steep = 1 - sqrt(saturate(1 - t * t));
    float2 from = middle + (uv - middle) / Zoom, bend = edge.yz * steep * Refraction * min(Depth, 160) * 0.9 * Unit;
    float3 c;
    if (Fringe > 0.01) c = float3(Behind(from - bend * (1 - 0.16 * Fringe)).r, Behind(from - bend).g, Behind(from - bend * (1 + 0.16 * Fringe)).b);
    else c = Behind(from - bend);
    c = lerp(c, Tint.rgb * (0.35 + 0.65 * Luma(c)) + Tint.rgb * 0.15, TintAmount);
    // The light: a thin line on the side of the lamp, a weaker one on the other side, and a soft shine over the round edge.
    float2 lamp = float2(cos(LightAngle * PI / 180), sin(LightAngle * PI / 180));
    float side = dot(edge.yz, lamp), thin = exp(edge.x / 2.2), wide = t * t * t;
    c += Highlight * (thin * (0.15 + pow(saturate(side), 2) + 0.45 * pow(saturate(-side), 3)) + wide * 0.35 * pow(saturate(side), 3));
    c += Rim * wide * 0.35;
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Frosted glass | Glass | Milk glass that hides what is behind it
input float Blur = 34 (2 to 120);
input float Grain = 0.35 (0 to 1);
input float Refraction = 0.6 (0 to 2);
input float Depth = 40 (5 to 200);
input float Highlight = 0.5 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input color Tint = #FFFFFF;
input float TintAmount = 0.16 (0 to 1);
input float Shadow = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    float2 size = ShapeSize(), px = uv / Unit;
    float inside = Cover(edge.x), shade = Shadow * 0.55 * exp(-max(Shape(uv - float2(0, 10) * Unit).x, 0) / 22) * (1 - inside);
    if (inside <= 0) return float4(0, 0, 0, shade);
    float t = saturate(1 + edge.x / min(Depth, min(size.x, size.y))), steep = 1 - sqrt(saturate(1 - t * t));
    // Every grain of the glass looks to a place of its own.
    float2 grain = (Hash2(floor(px * 0.8)) - 0.5) * Grain * Blur * 0.9;
    float3 c = Soft(uv - (edge.yz * steep * Refraction * Depth + grain) * Unit, Blur).rgb;
    c = lerp(c, Tint.rgb, TintAmount) + (Hash(floor(px)) - 0.5) * Grain * 0.09;
    float side = dot(edge.yz, float2(cos(LightAngle * PI / 180), sin(LightAngle * PI / 180)));
    c += Highlight * (exp(edge.x / 2) * (0.2 + 0.8 * pow(saturate(side), 2) + 0.35 * pow(saturate(-side), 3)) + t * t * t * 0.12);
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Crystal | Glass | A cut gem with flat faces around a clear middle
input float Faces = 14 (5 to 32);
input float Depth = 90 (20 to 250);
input float Refraction = 1 (0 to 2);
input float Fringe = 0.5 (0 to 1);
input float Sparkle = 0.6 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input color Tint = #DCE6FF;
input float Shadow = 0.35 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), q = InShape(uv), lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float px = min(Depth, min(size.x, size.y) * 0.6), t = max(-edge.x, 0) / px, n = floor(Faces + 0.5);
    float turn = atan2(q.y, q.x) / (2 * PI) * n, saw = abs((turn - floor(turn)) - 0.5) * 2;
    // Two rings of faces, like the crown of a gem: triangles at the edge, kites between them and the flat middle.
    float low = 0.62 - 0.42 * saw, high = 0.7 + 0.3 * saw;
    float ring = t < low ? 0 : t < high ? 1 : 2;
    float id = ring < 0.5 ? floor(turn) + 0.5 : floor(turn + 0.5);
    float2 rnd = Hash2(float2((frac(id / n + 1) * n) + 3, ring * 7 + 1)), face;
    sincos(id / n * 2 * PI + (rnd.x - 0.5) * 0.5, face.y, face.x);
    float tilt = ring < 0.5 ? 0.95 : ring < 1.5 ? 0.5 : 0;
    face = normalize(lerp(face, edge.yz, 0.35) + 0.0001) * tilt;
    float2 bend = (face * (0.7 + 0.6 * rnd.y) * 95 + (ring > 1.5 ? -q * 14 : 0)) * Refraction * Unit;
    float3 c = float3(PictureEdge(uv - bend * (1 - 0.22 * Fringe)).r, PictureEdge(uv - bend).g, PictureEdge(uv - bend * (1 + 0.22 * Fringe)).b);
    c *= lerp(1, Tint.rgb, 0.75);
    // Each face has its own light, and the light walks slowly from face to face.
    float lit = dot(face, lamp), glint = pow(0.5 + 0.5 * sin(Time * 0.5 + rnd.x * 40), 6) * (tilt > 0 ? 1 : 0);
    c = c * (1 + 0.55 * lit * Sparkle) + max(lit, 0) * max(lit, 0) * Sparkle * 0.26 + glint * Sparkle * 0.28 * lerp(1, Rainbow(rnd.y), Fringe * 0.6) + 0.02;
    // The cuts between the faces catch a thin light.
    float cut = min(abs(t - low), abs(t - high)) * px * 0.75;
    c += exp(-cut / 1.3) * 0.28 * Sparkle * step(0.001, t) + exp(edge.x / 2) * (0.25 + 0.5 * saturate(dot(edge.yz, lamp)));
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Prism glass | Glass | Thick glass that splits light into a rainbow
input float Refraction = 1.1 (0 to 2);
input float Depth = 80 (10 to 300);
input float Spread = 0.7 (0 to 1);
input float Fire = 0.6 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input color Tint = #FFFFFF;
input float Shadow = 0.35 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), lamp;
    sincos(LightAngle * PI / 180 + 0.12 * sin(Time * 0.3), lamp.y, lamp.x);
    float deep = min(Depth, min(size.x, size.y)), t = saturate(1 + edge.x / deep), steep = 1 - sqrt(saturate(1 - t * t));
    float2 bend = edge.yz * steep * Refraction * min(Depth, 160) * Unit;
    // Seven colors of light, each with its own bend.
    float3 c = 0, sum = 0;
    [unroll] for (int i = 0; i < 7; i++)
    {
        float at = i / 6.0;
        float3 part = saturate(1.25 - abs(at - float3(0.12, 0.5, 0.88)) * 3.2);
        c += PictureEdge(uv - bend * (1 + (at - 0.5) * 0.75 * Spread)).rgb * part;
        sum += part;
    }
    c = c / sum * lerp(1, Tint.rgb, 0.35 + 0.65 * t);
    // The light that crosses the glass comes out on the far side as a rainbow.
    float side = dot(edge.yz, lamp), away = saturate(-side), band = saturate(-edge.x / deep);
    float3 bow = saturate(1.3 - abs(band * 2.6 - 0.25 - float3(0.35, 0.7, 1.05)) * 2.6);
    c += bow * away * away * Fire * 0.55 * (0.4 + 0.6 * Spread);
    float3 coat = 0.5 + 0.5 * cos(6.2832 * (t * 1.6 + side * 0.3 + float3(0, 0.33, 0.67)));
    c += coat * t * t * t * Fire * 0.22;
    c += exp(edge.x / 2) * (0.2 + 0.75 * pow(saturate(side), 2) + 0.35 * away * away) + t * t * t * 0.3 * pow(saturate(side), 3);
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Soap film | Glass | A clear bubble with moving colors at its edge
input float Strength = 0.75 (0 to 1);
input float Reach = 90 (10 to 300);
input float Bands = 1.2 (0.3 to 4);
input float Vividness = 0.85 (0 to 1);
input float Speed = 0.5 (0 to 3);
input float LightAngle = -60 (-180 to 180);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    float inside = Cover(edge.x);
    if (inside <= 0) return 0;
    float2 size = ShapeSize(), q = InShape(uv), p = q * size, lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float t = saturate(1 + edge.x / min(Reach, min(size.x, size.y))), time = 100 * asin(0.97 * sin(Time * Speed / 100));
    // Noise breaks when its numbers are large, so this time turns back softly after some minutes.
    // The film flows down, so it is thicker below. Its thickness decides which colors stay.
    float swirl = Noise3(float3(p / 110 + float2(0, time * 0.12), time * 0.15));
    swirl = Noise3(float3(p / 170 + swirl * 1.6, time * 0.1 + 5));
    float rim = t * t * t, thick = Bands * (0.9 + 0.4 * q.y + 1.1 * swirl + 1.7 * rim);
    float3 film = 0.5 - 0.5 * cos(6.2832 * thick * float3(0.8, 1, 1.22));
    film = 0.06 + 0.94 * film * film;
    film = lerp(Luma(film), film, Vividness);
    float side = dot(edge.yz, lamp);
    float3 c = film * Strength * (0.2 + 1.1 * rim) + exp(edge.x / 2.2) * (0.3 + 0.5 * side * side) * Strength;
    // Two bent windows, one on the side of the lamp and a weak one across.
    float pane = smoothstep(0.35, 0.5, t) * smoothstep(0.86, 0.7, t);
    c += pane * (smoothstep(0.7, 1, side) * 0.25 + smoothstep(0.75, 1, -side) * 0.1) * Strength;
    // Light on light: the film never makes the picture behind it darker.
    return float4(1 - (1 - PictureEdge(uv).rgb) * (1 - saturate(c)), 1) * inside;
}

//# Obsidian | Glass | Dark glass with colors that flow along its edge
input color Body = #080A18;
input color First = #FF2F7A;
input color Second = #7A5CFF;
input color Third = #5FE6FF;
input float Width = 34 (5 to 150);
input float Strength = 0.9 (0 to 1);
input float Speed = 0.4 (0 to 3);
input float Shadow = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), q = InShape(uv);
    float t = saturate(1 + edge.x / min(Width, min(size.x, size.y))), wide = saturate(1 + edge.x / min(Width * 4, min(size.x, size.y)));
    float flow = dot(edge.yz, float2(0.32, 0.22)) + dot(q, float2(0.18, 0.1)) + t * 0.25 + frac(Time * Speed * 0.12);
    float3 color = Ramp(abs(frac(flow) * 2 - 1), First.rgb, Second.rgb, Third.rgb);
    // The wall turns away from the viewer: only there the color lives.
    float wall = t * t * (3 - 2 * t);
    float3 c = Body.rgb * (1 + 0.5 * saturate(-q.y)) + color * (wall * 0.95 + wide * wide * 0.13) * Strength;
    // A pale window of light on the upper edge.
    float up = saturate(-edge.z);
    c += smoothstep(0.25, 0.6, t) * smoothstep(0.98, 0.7, t) * up * up * 0.35 + exp(edge.x / 1.6) * (0.15 + 0.35 * up);
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Ice | Glass | A block of ice with white frost along its edge
input float Frost = 0.6 (0 to 1);
input float FrostDepth = 70 (10 to 200);
input float Clear = 0.45 (0 to 1);
input float Refraction = 0.8 (0 to 2);
input float Sparkle = 0.5 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input color Color = #2B8FD6;
input float Shadow = 0.3 (0 to 1);

// Frost needles: two thin nets of ridges that bend each other.
float Needles(float2 p)
{
    float2 bent = p + float2(Waves(p * 0.6), Waves(p * 0.6 + 40)) * 0.9;
    float a = 1 - abs(Waves(bent * float2(2.6, 0.8))), b = 1 - abs(Waves(Turn(bent, 1.1) * float2(3.1, 0.9) + 17));
    return pow(saturate(max(a, b)), 7);
}

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 half_ = ShapeSize(), p = InShape(uv) * half_, lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    // The way through the ice is longer in the middle, and there it takes more of the red and green light away.
    float deep = max(-edge.x, 0), thick = 1 - exp(-deep / (0.45 * min(half_.x, half_.y)));
    float2 lump = float2(Waves(p / 85), Waves(p / 85 + 9.7));
    float2 bend = (edge.yz * exp(-deep / 26) * 34 + lump * 16) * Refraction;
    float3 behind = Soft(uv - bend * Unit, 5 + 16 * (1 - Clear)).rgb;
    float3 body = lerp(1, Color.rgb, 0.35 + 0.6 * thick);
    float3 c = lerp(body * (0.5 + 0.35 * lump.x), behind * body, Clear);
    // White threads and small bubbles inside.
    float veil = pow(saturate(1 - abs(Waves(p / 130 + lump * 0.8)) * 5), 3);
    c += veil * 0.1 * float3(0.85, 0.95, 1);
    // Frost grows from the edge. The needles go deeper in some places.
    float reach = FrostDepth * (0.55 + 0.9 * saturate(0.5 + 0.7 * Waves(p / 60 + 31)));
    float cold = saturate(1 - deep / max(reach, 1)), needles = Needles(p / 17);
    float white = saturate(Frost * cold * (0.35 * cold + 1.5 * needles * (0.4 + cold)));
    c = lerp(c, float3(0.9, 0.96, 1), white);
    // Light on the surface, and small crystals that shine one after the other.
    float side = dot(edge.yz, lamp);
    c += exp(-deep / 2.5) * (0.22 + 0.55 * saturate(side)) + exp(-deep / 30) * saturate(side) * 0.16 + 0.1 * saturate(dot(lump, lamp));
    float2 cell = floor(p / 9), rnd = Hash2(cell), at = p / 9 - cell - 0.2 - 0.6 * rnd.yx;
    float glint = step(0.86, rnd.x) * pow(0.5 + 0.5 * sin(Time * (0.6 + rnd.y) + rnd.x * 90), 8) * saturate(1 - length(at) * 5);
    c += glint * Sparkle * (0.25 + white) * 1.3;
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Polished metal | Metal | Chrome, gold or copper with a studio in it
input choice Metal = Chrome (Chrome, Gold, Copper, Rose, Black);
input float Bevel = 26 (3 to 150);
input float Dome = 0.5 (0 to 1);
input float Softness = 0.4 (0 to 1);
input float Accent = 0.35 (0 to 1);
input float Speed = 0.5 (0 to 3);
input float Shadow = 0.4 (0 to 1);

// The room that the metal shows: a dark floor, a pale ceiling, a large lamp in front and dark walls at the sides.
float3 Studio(float3 r, float soft)
{
    float up = -r.y;
    // The floor is darkest far away, at the horizon, and gets lighter near the metal.
    float wide = 0.06 + 0.5 * soft;
    float3 c = lerp(lerp(0.6, 0.17, smoothstep(-0.85, -0.05, up)), lerp(0.4, 0.62, saturate(up)), smoothstep(-wide, wide, up + 0.08));
    c += float3(0.25, 0.55, 1) * 0.35 * Accent * exp(-pow((up + 0.42) / 0.26, 2));
    float2 p = r.xy / max(r.z + 0.5, 0.12), q = abs(p - float2(0, -0.62)) - float2(0.9, 0.34);
    float d = length(max(q, 0)) + min(max(q.x, q.y), 0), s = 0.04 + 0.45 * soft;
    c += 0.6 * smoothstep(s, -s * 0.6, d);
    c *= lerp(1, 0.35, smoothstep(0.55, 0.95, abs(r.x)));
    c += float3(1, 0.5, 0.15) * 0.4 * Accent * exp(-pow((d - 0.06) / 0.07, 2));
    return c;
}
float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), o = (uv - (Box.xy + Box.zw) * 0.5) / Unit / size;
    float t = saturate(1 + edge.x / min(Bevel, min(size.x, size.y)));
    float2 tilt = edge.yz * t * t * 0.9 + o * Dome * 0.34;
    float3 n = normalize(float3(tilt, sqrt(max(1 - dot(tilt, tilt), 0.04)))), r = 2 * n.z * n - float3(0, 0, 1);
    // The room turns a little from side to side.
    r.xz = Turn(r.xz, 0.3 * sin(Time * Speed * 0.35));
    r.yz = Turn(r.yz, 0.1 * sin(Time * Speed * 0.23 + 1));
    float3 c = Studio(r, saturate(Softness + 0.25 * (1 - t)));
    float3 tint = Metal < 0.5 ? float3(0.95, 0.97, 1) : Metal < 1.5 ? float3(1, 0.74, 0.3) : Metal < 2.5 ? float3(0.98, 0.56, 0.38) : Metal < 3.5 ? float3(1, 0.68, 0.64) : float3(0.24, 0.25, 0.28);
    // Colored metal is deeper in its dark parts, and its brightest light is almost white.
    c = pow(max(tint, 0.01), lerp(1.9, 0.5, saturate(c * 1.25))) * c * (Metal < 0.5 ? 1 : 1.3);
    c += exp(edge.x / 1.6) * 0.3 * saturate(0.4 - edge.z) * tint;
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Liquid metal | Metal | Melted chrome that flows slowly
input color Light = #EEF0F6;
input color Dark = #17181C;
input float Ripple = 0.5 (0 to 1);
input float Scale = 260 (80 to 800);
input float Fringe = 0.25 (0 to 1);
input float Speed = 0.5 (0 to 3);
input float Bevel = 50 (5 to 200);
input float Shadow = 0.4 (0 to 1);

float Fold(float2 q)
{
    float t = Time * Speed * 0.4;
    [unroll] for (int i = 0; i < 4; i++) q += 0.55 * sin(q.yx * 1.35 + float2(t * 0.7, -t * 0.55) + i * 1.9);
    return sin(q.x + 0.6 * q.y);
}
// How bright the room is at a height: a floor, a dark line at the horizon, a wall, and one large lamp.
float Room(float x)
{
    float floor_ = 0.62 - 0.56 * smoothstep(-0.8, -0.03, x), wall = 0.34 + 0.4 * smoothstep(0, 0.38, x) - 0.35 * smoothstep(0.34, 0.4, x) + 0.65 * smoothstep(0.41, 0.52, x);
    return lerp(floor_, wall, smoothstep(-0.05, 0.05, x));
}
float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), q = InShape(uv), p = q * size * 3 / Scale + float2(1.9, 0.6);
    float t = saturate(1 + edge.x / min(Bevel, min(size.x, size.y)));
    // The melt runs along the wall and does not go through it.
    p -= edge.yz * t * t * 0.5;
    const float e = 0.03;
    float h = Fold(p);
    float2 slope = (float2(Fold(p + float2(e, 0)), Fold(p + float2(0, e))) - h) / e;
    float2 tilt = slope * Ripple * 0.5 + edge.yz * t * t * 0.95 + q * 0.12;
    float look = (-tilt.y * 0.85 + tilt.x * 0.4) / sqrt(1 + dot(tilt, tilt)) + 0.12, split = Fringe * 0.09 * saturate(length(tilt));
    float3 room = float3(Room(look + split), Room(look), Room(look - split));
    float3 c = lerp(Dark.rgb, Light.rgb, saturate(room));
    c += Light.rgb * exp(edge.x / 1.8) * 0.35 * saturate(0.5 - edge.z);
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Brushed metal | Metal | Matt metal with fine lines from a brush
input choice Metal = Steel (Steel, Gold, Copper, Bronze, Black);
input choice Brush = Straight (Straight, Round);
input float Direction = 0 (-90 to 90);
input float Grain = 0.5 (0 to 1);
input float Bevel = 12 (2 to 80);
input float LightAngle = -60 (-180 to 180);
input float Speed = 0.4 (0 to 3);
input float Shadow = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), p = InShape(uv) * size, lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float sway = 0.18 * sin(Time * Speed * 0.4), grain, shine;
    [branch] if (Brush < 0.5)
    {
        // The lines smear every reflection across them, so the lamp becomes a wide soft band.
        float2 a = Turn(p, -Direction * PI / 180);
        float across = a.y / max(abs(sin(Direction * PI / 180)) * size.x + abs(cos(Direction * PI / 180)) * size.y, 1);
        grain = Noise(float2(a.x * 0.006, a.y * 0.75)) * 0.45 + Noise(float2(a.x * 0.02 + 40, a.y * 0.4)) * 0.35 + Noise(float2(a.x * 0.003 + 90, a.y * 0.09)) * 0.2;
        float at = across - lamp.y * 0.45 - sway, low = across + 0.75 - sway * 0.5;
        shine = exp(-at * at * 5) + 0.35 * exp(-low * low * 14);
    }
    else
    {
        // Lines in rings: the light stands in two fans around the middle.
        float r = length(p), a = atan2(p.y, p.x), fan = cos(a - LightAngle * PI / 180 - sway), other = cos(a * 2 + 1.3 + sway);
        float2 way = p / max(r, 0.001);
        grain = Noise3(float3(way * 1.5, r * 0.7)) * 0.6 + Noise3(float3(way * 4 + 9, r * 0.33)) * 0.4;
        shine = pow(abs(fan), 7) * 0.95 + pow(saturate(other), 5) * 0.25;
        shine *= smoothstep(0, 0.12 * size.y, r) * 0.9 + 0.1;
    }
    float3 tint = Metal < 0.5 ? float3(0.86, 0.88, 0.92) : Metal < 1.5 ? float3(0.98, 0.76, 0.38) : Metal < 2.5 ? float3(0.95, 0.58, 0.42) : Metal < 3.5 ? float3(0.68, 0.48, 0.3) : float3(0.22, 0.23, 0.26);
    float light = 0.36 + 0.42 * shine + (grain - 0.5) * Grain * (0.4 + 0.5 * shine);
    float side = dot(edge.yz, lamp), t = saturate(1 + edge.x / min(Bevel, min(size.x, size.y)));
    light += smoothstep(0, 0.35, t) * (side * 0.28 + 0.03) + exp(edge.x / 1.5) * 0.2 * saturate(side + 0.3);
    float3 c = pow(max(tint, 0.01), lerp(1.7, 0.85, saturate(light * 1.2))) * light * (Metal < 0.5 ? 1 : 1.15);
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Carbon fiber | Metal | Black woven fibers under a clear coat
input color Fiber = #8E939E;
input color Resin = #0A0B0D;
input float Weave = 18 (8 to 60);
input choice Pattern = Twill (Twill, Plain);
input float Coat = 0.5 (0 to 1);
input float Bevel = 14 (2 to 80);
input float LightAngle = -60 (-180 to 180);
input float Shadow = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), q = InShape(uv), p = q * size / Weave, i = floor(p), f = p - i, lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    // Twill: each thread goes over two and under two, one step further in every row. That makes the diagonal lines.
    float run = Pattern < 0.5 ? 2 : 1, step_ = frac((i.x + i.y) / (2 * run)) * 2 * run;
    bool upright = step_ < run - 0.25;
    float across = (upright ? f.x : f.y) - 0.5, along = ((upright ? step_ + f.y : step_ - run + f.x) / run) * 2 - 1;
    float at = along - (upright ? lamp.y : lamp.x) * 0.5;
    float sheen = exp(-at * at * 2.2) * (upright ? 1 : 0.6) * (1 - 2.6 * across * across);
    sheen *= 0.8 + 0.4 * Noise(upright ? float2(p.x * 9, p.y * 0.4) : float2(p.y * 9 + 50, p.x * 0.4));
    float gap = smoothstep(0.5, 0.36, abs(across)) * smoothstep(1, 0.8, abs(along));
    // A large soft light over the whole plate, so the weave is not the same everywhere.
    float wide = 0.55 + 0.45 * dot(q, lamp) * 0.7;
    float3 c = Resin.rgb + Fiber.rgb * sheen * (0.25 + 0.75 * gap) * wide * 0.6;
    float t = saturate(1 + edge.x / min(Bevel, min(size.x, size.y))), side = dot(edge.yz, lamp);
    float sweep = dot(q, float2(0.35, 1)) + 0.25 * q.x * q.x;
    c += Coat * (0.13 * smoothstep(-0.1, -0.22, sweep) * smoothstep(-1.3, -0.3, sweep) + smoothstep(0.1, 0.6, t) * (0.06 + 0.4 * pow(saturate(side), 2)) + exp(edge.x / 1.5) * (0.12 + 0.4 * saturate(side)));
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Holographic foil | Metal | A silver sticker with rainbow colors
input float Vividness = 0.6 (0 to 1);
input float Patches = 260 (60 to 900);
input float Wrinkles = 0.4 (0 to 1);
input float Glitter = 0.35 (0 to 1);
input float Brightness = 0.85 (0.2 to 1);
input float Speed = 0.5 (0 to 3);
input float Shadow = 0.35 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), p = InShape(uv) * size, q = p / Patches;
    // Noise breaks when its numbers are large, so this time turns back softly after some minutes.
    float time = 100 * asin(0.97 * sin(Time * Speed / 100));
    float2 fold = float2(Waves(q * 1.7 + 3), Waves(q * 1.7 + 19)) * Wrinkles;
    float t = saturate(1 + edge.x / 18), tilt = dot(edge.yz, float2(0.6, -0.8)) * t * t * 0.4;
    float patch_ = Waves(q + fold * 0.7 + float2(time * 0.03, 0)) + 0.4 * Waves(q * 2.1 + fold - float2(0, time * 0.04));
    float hue = patch_ * 0.55 + dot(q, float2(0.18, 0.26)) + tilt + frac(time * 0.05) + fold.x * 0.4;
    float3 rainbow = 0.76 + 0.36 * cos(6.2832 * (hue + float3(0, 0.33, 0.67)));
    float gloss = 0.92 + 0.2 * patch_ + 0.45 * fold.y + 0.14 * sin(dot(q, float2(2.6, 3.4)) + patch_ * 2 + time * 0.25);
    float3 c = lerp(float3(0.8, 0.82, 0.86), rainbow, Vividness) * gloss;
    // Flakes in the foil. Each one shines for a moment, and then the next.
    float2 g = p / 5, i = floor(g);
    float3 h = Hash3(i);
    float flake = step(0.86, h.x) * smoothstep(0.42, 0.2, length(g - i - 0.5)) * pow(0.5 + 0.5 * sin(time * 1.2 + h.y * 60 + patch_ * 6), 5);
    c += flake * Glitter * lerp(1, Rainbow(h.z), 0.4) * 0.9;
    c = c * Brightness + exp(edge.x / 1.8) * (0.2 + 0.4 * saturate(-edge.z)) + tilt * 0.25;
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Neon | Light | A bright glass tube along the edge
input color Tube = #00D5FF;
input color SecondColor = #FF2FA8;
input float Mix = 0.9 (0 to 1);
input float Thickness = 14 (4 to 50);
input float Glow = 0.7 (0 to 1);
input color Back = #66000A14;
input bool Unsteady = false;

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float2 q = InShape(uv);
    float w = Thickness * 0.5, off = edge.x + w + 2, r = abs(off), x = saturate(r / w);
    float power = 1;
    // An old tube: it goes a little darker now and then, slowly enough for every eye.
    if (Unsteady > 0.5) power = 0.72 + 0.28 * smoothstep(0.25, 0.5, Noise(float2(100 * asin(0.97 * sin(Time / 75)), 3)));
    float3 color = lerp(Tube.rgb, SecondColor.rgb, Mix * smoothstep(-0.7, 0.7, q.y * 0.8 + q.x * 0.35));
    float round = sqrt(saturate(1 - x * x)), tube = Cover(r - w);
    float3 c = lerp(color * (0.8 + 0.2 * round), 1, smoothstep(0.45, 1, round) * 0.75);
    c += 0.35 * exp(-pow((off - w * 0.45 * -edge.z) / (w * 0.22), 2)) * saturate(-edge.z);
    float room = saturate(1 - max(edge.x, 0) / 92), far = max(r - w, 0);
    float glow = (0.6 * exp(-far / 9) + 0.32 * exp(-far / 34)) * Glow * power * (edge.x > 0 ? room * room : 1);
    float3 halo = color * glow;
    float4 under = Over(float4(halo, max(halo.r, max(halo.g, halo.b)) * 0.9 + 0.001), float4(Back.rgb, 1) * Back.a * Cover(edge.x + 2));
    under.rgb = min(under.rgb, under.a);
    return Over(float4(saturate(c * power), 1) * tube, under);
}

//# Running light | Light | Lights that run around a dark shape
input color First = #3DB8FF;
input color Second = #FF5FA2;
input float Lights = 2 (1 to 6);
input float Length = 0.6 (0.1 to 1);
input float Thickness = 6 (1 to 30);
input float Glow = 0.7 (0 to 1);
input float Speed = 0.5 (0 to 3);
input color Back = #CC0A0E1A;

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float2 size = ShapeSize(), p = InShape(uv) * sqrt(size);
    float n = floor(Lights + 0.5), turn = atan2(p.y, p.x) / (2 * PI) - frac(Time * Speed * 0.09) + 1;
    float at = frac(turn * n), id = floor(frac(turn) * n);
    // A sharp head and a long tail. The head has a short soft front, so it has no hard cut.
    float fall = lerp(9, 1.6, Length), tail = exp((at - 1) * fall), front = pow(saturate(1 - at / (0.03 * n)), 2) * (1 - exp(-fall)), body = tail + front;
    float3 color = lerp(First.rgb, Second.rgb, n < 1.5 ? 1 - at : frac(id / 2) * 2), before = n < 1.5 ? First.rgb : lerp(First.rgb, Second.rgb, frac(((id < 0.5 ? n : id) - 1) / 2) * 2);
    color = (color * tail + before * front) / max(body, 0.001);
    float off = abs(edge.x + Thickness * 0.5), line_ = Cover(off - Thickness * 0.5), far = max(off - Thickness * 0.5, 0);
    float room = saturate(1 - max(edge.x, 0) / 92);
    float glow = (0.8 * exp(-far / 8) + 0.6 * exp(-far / 32)) * Glow * room * room * body;
    float3 c = color * (glow + line_ * (0.1 + body)) + line_ * pow(body, 3) * 0.7;
    c = saturate(c);
    float4 light = float4(c, max(c.r, max(c.g, c.b)));
    return Over(light, float4(Back.rgb, 1) * Back.a * Cover(edge.x));
}

//# Rim light | Light | Two colored lamps behind a dark shape
input color Body = #0A0C14;
input color FirstLamp = #FFB347;
input color SecondLamp = #4F8CFF;
input float LightAngle = -140 (-180 to 180);
input float Strength = 0.8 (0 to 1);
input float Reach = 70 (10 to 92);
input float Speed = 0.4 (0 to 3);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), a = LightAngle * PI / 180 + 0.35 * sin(Time * Speed * 0.3), b = LightAngle * PI / 180 + PI * 0.9 + 0.35 * sin(Time * Speed * 0.23 + 2);
    float2 one = float2(cos(a), sin(a)), two = float2(cos(b), sin(b)), o = (uv - (Box.xy + Box.zw) * 0.5) / Unit;
    // Away from the edge the light also looks at the middle of the shape, so there is no hard line behind a corner.
    float2 way = normalize(lerp(edge.yz, o / max(length(o), 0.001), 0.25 + 0.5 * saturate(edge.x / 40)) + 0.0001);
    float2 lit = saturate(float2(dot(way, one), dot(way, two)) * 0.62 + 0.38);
    lit *= lit;
    float3 lamp = (FirstLamp.rgb * lit.x + SecondLamp.rgb * lit.y) * Strength;
    float d = max(edge.x, 0), room = saturate(1 - d / (Reach * 1.02 + 1));
    float3 air = lamp * (0.9 * exp(-d / 7) + 1.0 * exp(-d / (Reach * 0.5))) * room * room;
    // The rim burns almost to white where a lamp hits it.
    float2 near = saturate(float2(dot(edge.yz, one), dot(edge.yz, two)) * 0.62 + 0.38);
    near *= near;
    float3 rim = (FirstLamp.rgb * near.x + SecondLamp.rgb * near.y) * Strength, c = Body.rgb;
    c += rim * (0.3 * exp(edge.x / 18) + 1.1 * exp(edge.x / 2.4)) + dot(near, 1) * Strength * 0.5 * exp(edge.x / 1.4);
    air = saturate(air);
    return Over(float4(saturate(c), 1) * inside, float4(air, max(air.r, max(air.g, air.b))));
}

//# Hologram | Light | A see-through projection with fine lines
input color Color = #5EC8FF;
input float Brightness = 0.7 (0 to 1);
input float Body = 0.4 (0 to 1);
input float Lines = 7 (4 to 30);
input float Rings = 0.4 (0 to 1);
input float Unrest = 0.3 (0 to 1);
input float Speed = 0.5 (0 to 3);

float4 Draw(float2 uv)
{
    // The beam is not quite still: some rows move a little to the side.
    float row = uv.y / Unit.y, time = Time * Speed;
    float wave = Noise(float2(row * 0.03, 100 * asin(0.97 * sin(time / 60)))) - 0.5, slip = smoothstep(0.35, 0.5, abs(wave)) * sign(wave) * Unrest * 14 + sin(row * 0.02 + time) * Unrest * 1.5;
    uv.x += slip * Unit.x;
    float3 edge = Shape(uv);
    if (edge.x > 60) return 0;
    float inside = Cover(edge.x), y = InShape(uv).y, d = max(edge.x, 0);
    float rim = exp(edge.x / 3) + 0.4 * exp(edge.x / 22);
    float rings = pow(0.5 + 0.5 * cos(edge.x / 26 * 6.2832 + time * 1.5), 10) * exp(edge.x / 90);
    float scan = 0.62 + 0.38 * sin((row / Lines - time * 0.6) * 6.2832);
    float bar = frac(y * 0.4 - time * 0.09), sweep = pow(bar, 14) * smoothstep(1, 0.985, bar);
    float light = (Body * 0.55 + rim * 0.85 + rings * Rings * 0.5 + sweep * 0.3) * scan;
    light *= 0.93 + 0.07 * sin(time * 5) * Unrest + (Hash(floor(uv / Unit / 2) + floor(frac(time / 60) * 600)) - 0.5) * 0.25 * Unrest;
    float glow = (0.28 * exp(-d / 5) + 0.16 * exp(-d / 16)) * saturate(1 - d / 60);
    float3 c = Color.rgb * light * 1.15 + pow(saturate(light), 3) * 0.35;
    c = saturate(lerp(Color.rgb * glow, c, inside) * Brightness * 1.2);
    return float4(c, max(max(c.r, max(c.g, c.b)), inside * 0.25 * Brightness));
}

//# Nebula | Light | Clouds of gas and stars in a glass shape
input color Veil = #2A3FA8;
input color Gas = #D8486E;
input color Core = #FFD9B0;
input float Scale = 190 (80 to 900);
input float Brightness = 0.45 (0 to 1);
input float Stars = 0.6 (0 to 1);
input float Speed = 0.4 (0 to 3);
input float Shadow = 0.35 (0 to 1);

float Star(float2 p, float cell, float time)
{
    p /= cell;
    float2 i = floor(p), f = p - i;
    float3 h = Hash3(i + cell);
    float r = length(f - 0.2 - h.xy * 0.6) * cell;
    return step(0.72, h.z) * exp(-r * r / (0.7 + 2.5 * h.x * h.x)) * (0.65 + 0.35 * sin(time * 1.5 + h.y * 50));
}
float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    if (inside <= 0) return float4(0, 0, 0, shade);
    float2 size = ShapeSize(), p = InShape(uv) * size;
    float t = saturate(1 + edge.x / min(70, min(size.x, size.y))), steep = 1 - sqrt(saturate(1 - t * t)), time = 100 * asin(0.97 * sin(Time * Speed / 100));
    // Noise breaks when its numbers are large, so this time turns back softly after some minutes.
    p -= edge.yz * steep * 60;
    float2 q = p / Scale + 4.3;
    float a = Fbm3(float3(q + float2(time * 0.02, 0), time * 0.05));
    float b = Fbm3(float3(q * 1.7 + a * 2.2 + 7, time * 0.06 + 3));
    float cloud = smoothstep(0.25, 0.65, b), hot = smoothstep(0.5, 0.75, b) * smoothstep(0.42, 0.62, a), dust = smoothstep(0.5, 0.3, a);
    float3 c = Veil.rgb * (0.15 + 0.9 * a * a) + lerp(Veil.rgb, Gas.rgb, smoothstep(0.38, 0.58, a)) * cloud * 0.95 + Core.rgb * hot * 0.6;
    c *= 1 - 0.55 * dust * cloud;
    c = c * Brightness * 1.25 + (Star(p, 34, time) + 0.6 * Star(p + 11, 17, time)) * Stars * (1 - 0.7 * cloud);
    float up = saturate(-edge.z);
    c += exp(edge.x / 2) * (0.12 + 0.45 * up * up) + Veil.rgb * t * t * t * 0.35 + smoothstep(0.35, 0.6, t) * smoothstep(0.95, 0.7, t) * up * up * up * 0.12;
    return Over(float4(saturate(Unband(c, uv)), 1) * inside, float4(0, 0, 0, shade));
}

//# Particles | Light | Points of light that drift in the shape
input color First = #FFE2A8;
input color Second = #6FB7FF;
input float Amount = 0.6 (0 to 1);
input float Dot = 5 (2 to 20);
input float Loose = 0.4 (0 to 1);
input float Speed = 0.5 (0 to 3);
input color Back = #990A1020;

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float2 p = InShape(uv) * ShapeSize();
    float time = Time * Speed, wide = 8 + 60 * Loose;
    // Most points are in the shape, more of them near its edge. A few are on their way back to it.
    float fill = edge.x < 0 ? 0.45 + 0.55 * exp(edge.x / 45) : 0.75 * pow(saturate(1 - edge.x / wide), 2);
    float3 c = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float cell = Dot * (3.2 + i * 1.1);
        float2 g = Turn(p, i * 1.1) / cell + float2(frac(time * 0.004 * (i + 1)) * 64, i * 17), at = floor(g), f = g - at;
        at.x = fmod(at.x + 6400, 64);
        float3 h = Hash3(at + i * 31);
        float2 walk = 0.5 + 0.26 * sin(time * (0.4 + h.xy * 0.5) + h.yz * 40);
        float r = length(f - walk) * cell / (Dot * (0.35 + 0.45 * h.z));
        float on = smoothstep(0, 0.12, Amount * fill * 1.1 - h.y), pulse = 0.6 + 0.4 * sin(time * (0.5 + h.x) + h.z * 50);
        c += lerp(First.rgb, Second.rgb, h.x) * on * pulse * (exp(-r * r * 2.5) + 0.12 * saturate(1 - r / 2.6));
    }
    c = saturate(c);
    return Over(float4(c, max(c.r, max(c.g, c.b))), float4(Back.rgb, 1) * Back.a * Cover(edge.x));
}

//# Gradient | Matter | A plain fill with two or three colors
input color First = #2563EB;
input color Second = #7C3AED;
input color Third = #DB2777;
input bool ThreeColors = false;
input float Angle = 45 (-180 to 180);
input float Line = 0 (0 to 40);
input color LineColor = #FFFFFF;
input float Shadow = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), p = InShape(uv) * size, way;
    sincos(Angle * PI / 180, way.y, way.x);
    float t = saturate(dot(p, way) / max(dot(abs(way), size), 1) * 0.5 + 0.5);
    // Squares of the colors: the middle between two colors does not get dark.
    float4 a = First * First, b = Second * Second, d = Third * Third;
    float4 c = sqrt(ThreeColors < 0.5 ? lerp(a, b, t) : t < 0.5 ? lerp(a, b, Ease(t * 2)) : lerp(b, d, Ease(t * 2 - 1)));
    c.rgb = saturate(Unband(c.rgb, uv));
    float line_ = Line > 0.05 ? 1 - Cover(edge.x + Line) : 0;
    c = lerp(float4(c.rgb * c.a, c.a), float4(LineColor.rgb, 1) * LineColor.a, line_) * inside;
    // The shadow lies only around the shape, so it does not make a clear color dark.
    return Over(c, float4(0, 0, 0, shade * (1 - inside)));
}

//# Plastic | Matter | Smooth shiny plastic in one color
input color Color = #2F6FE4;
input float Bevel = 46 (5 to 200);
input float Gloss = 0.6 (0 to 1);
input float Softness = 0.35 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input float Shadow = 0.4 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), o = (uv - (Box.xy + Box.zw) * 0.5) / Unit / size, lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float t = saturate(1 + edge.x / min(Bevel, min(size.x, size.y))), side = dot(edge.yz, lamp);
    float form = side * t * t * 0.42 + dot(o, lamp) * 0.1;
    float3 c = Color.rgb * (0.86 + form);
    // Light goes a short way into plastic, so the side away from the lamp glows in a warm, full color and is not grey.
    c += Color.rgb * Color.rgb * t * saturate(-side) * 0.35;
    float s = 0.03 + 0.2 * Softness;
    float lampBox = smoothstep(0.34 - s, 0.34 + s, t) * smoothstep(0.78 + s, 0.78 - s, t) * smoothstep(0.45 - s, 0.62 + s, side);
    float back = smoothstep(0.55, 0.75, t) * smoothstep(1, 0.8, t) * smoothstep(0.6, 0.95, -side);
    c += Gloss * (lampBox * 0.75 + back * 0.16 + exp(edge.x / 2) * (0.1 + 0.25 * saturate(side)) + 0.07 * saturate(dot(o, lamp)));
    return Over(float4(saturate(Unband(c, uv)), 1) * inside, float4(0, 0, 0, shade));
}

//# Water | Matter | Clear water with waves and light in it
input color Color = #0A8FC4;
input float Depth = 0.6 (0 to 1);
input float Waviness = 0.4 (0 to 1);
input float Scale = 170 (50 to 600);
input float Light = 0.5 (0 to 1);
input float Foam = 0.4 (0 to 1);
input float Speed = 0.6 (0 to 3);
input float Shadow = 0.3 (0 to 1);

float Swell(float2 q)
{
    float t = Time * Speed, h = 0;
    q += 0.35 * sin(q.yx * 1.7 + float2(t * 0.5, -t * 0.4));
    h = sin(q.x * 1.6 + q.y * 0.7 + t * 0.9) + 0.6 * sin(q.y * 2.7 - q.x * 0.9 - t * 1.1);
    q += 0.3 * sin(q.yx * 2.9 - t * 0.6);
    return h * 0.5 + 0.3 * sin(q.x * 4.1 + q.y * 3.3 + t * 1.3) + 0.2 * sin(q.y * 6.1 - q.x * 3.7 - t * 1.6);
}
float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    if (inside <= 0) return float4(0, 0, 0, shade);
    float2 size = ShapeSize(), p = InShape(uv) * size, q = p / Scale * 2;
    float t = saturate(1 + edge.x / min(60, min(size.x, size.y))), time = 100 * asin(0.97 * sin(Time * Speed / 100));
    // Noise breaks when its numbers are large, so this time turns back softly after some minutes.
    const float e = 0.05;
    float h = Swell(q);
    float2 slope = (float2(Swell(q + float2(e, 0)), Swell(q + float2(0, e))) - h) / e * Waviness;
    float3 c = PictureEdge(uv - (slope * 9 + edge.yz * t * t * 45) * Unit).rgb;
    // Thick water keeps its own color and takes the others away.
    float thick = Depth * (1 - 0.65 * t * t) * 2.6;
    c = c * exp(-(1 - Color.rgb) * thick) + Color.rgb * (1 - exp(-thick * 0.55)) * 0.55;
    // The net of light on the ground of a pool.
    float2 v = q * 1.5 + slope * 0.25;
    [unroll] for (int i = 0; i < 3; i++) v += 0.55 * sin(v.yx * 1.6 + float2(time * 0.5, -time * 0.42) + i * 2.1);
    float net = pow(saturate(1 - abs(sin(v.x))), 5) + pow(saturate(1 - abs(sin(v.y + 0.7))), 5);
    c += (0.35 + 0.65 * Color.rgb) * net * Light * 0.3;
    // The sky shines on the waves that lean to it.
    float up = saturate(-slope.y * 0.35 + 0.1 * slope.x), glint = pow(saturate(dot(normalize(float3(slope * 0.5 + edge.yz * t * t, 1)), normalize(float3(0.45, -0.75, 1)))), 60);
    c += float3(0.75, 0.9, 1) * (up * up * 0.35 + glint * 0.45);
    float shore = Noise(p / 9 + slope * 2 + time * 0.3) * 0.5 + 0.5 * Noise(p / 22 - time * 0.2);
    c = lerp(c, float3(0.93, 0.98, 1), Foam * saturate(smoothstep(-15, 0, edge.x + (shore - 0.5) * 16) * (0.35 + shore) + exp(edge.x / 1.6) * 0.4));
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade));
}

//# Goo | Matter | Thick wet drops that grow together to the shape
input color Color = #37B95A;
input float Drops = 84 (30 to 200);
input float Merge = 0.6 (0 to 1);
input float Rough = 26 (0 to 60);
input float Shine = 0.6 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input float Speed = 0.4 (0 to 3);
input float Shadow = 0.35 (0 to 1);

// x is how high the drops are at a place, from 0 to about 1. yz is the slope.
float3 Drop(float2 p)
{
    p /= Drops;
    float2 i = floor(p), f = p - i;
    float k = lerp(6, 2.2, Merge), time = Time * Speed;
    float3 sum = 0;
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y), h = Hash2(i + g), v = f - g - 0.5 - 0.3 * sin(time * (0.6 + 0.6 * h.yx) + h * 6.2832);
            float w = exp(-k * dot(v, v) * (1.15 - 0.3 * h.x));
            sum += float3(w, -2 * k * v * w);
        }
    // A soft limit, so drops that lie together are one flat mass and not a mountain.
    float top = 1 - exp(-1.5 * sum.x);
    return float3(top, sum.yz * 1.5 * (1 - top));
}
float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float2 size = ShapeSize(), p = InShape(uv) * size, lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float3 drop = Drop(p);
    // Where a drop is high the edge goes out, and between drops it goes in.
    float d = edge.x + (0.62 - drop.x) * Rough * 1.6, inside = Cover(d * 0.8), shade = 0;
    float2 away = uv - float2(0, 10) * Unit;
    [branch] if (d > -2) { shade = saturate(1 - max(Shape(away).x + (0.62 - drop.x) * Rough, 0) / 70); shade *= shade * shade * Shadow * 0.55; }
    float t = saturate(1 + d / min(34, min(size.x, size.y)));
    float2 tilt = edge.yz * t * t * 1.3 - drop.yz * 0.32;
    float3 n = normalize(float3(tilt, 1)), l = normalize(float3(lamp, 0.9));
    float thick = saturate(drop.x * 0.8 + 0.25 - 0.6 * t * t), light = dot(n, l) * 0.5 + 0.5;
    float3 c = Color.rgb * (0.3 + 0.75 * light) * lerp(1.25, 0.8, thick) + Color.rgb * Color.rgb * (1 - thick) * 0.35;
    float gleam = pow(saturate(dot(n, normalize(l + float3(0, 0, 1)))), 90);
    c += Shine * (smoothstep(0.25, 0.7, gleam) * 0.75 + (1 - n.z) * (1 - n.z) * 0.9 + 0.12 * saturate(-n.y));
    return Over(float4(saturate(c), 1) * inside, float4(0, 0, 0, shade * saturate(1 - max(edge.x, 0) / 92)));
}

//# Smoke | Matter | Smoke that turns slowly behind glass
input color Smoke = #C9D3E6;
input color Deep = #5A4B9C;
input color Back = #E60B0E18;
input float Density = 0.5 (0 to 1);
input float Scale = 180 (80 to 900);
input float Speed = 0.5 (0 to 3);
input float Shadow = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55 * (1 - inside); }
    if (inside <= 0) return float4(0, 0, 0, shade);
    float2 size = ShapeSize(), p = InShape(uv) * size;
    float wall = exp(edge.x / 16), time = 100 * asin(0.97 * sin(Time * Speed / 100));
    // Noise breaks when its numbers are large, so this time turns back softly after some minutes.
    // The smoke cannot leave: at the wall it turns and runs along it.
    float2 q = p / Scale + 5.2 - edge.yz * wall * 0.12 + float2(-edge.z, edge.y) * wall * 0.1;
    q.y += time * 0.05;
    float2 curl = float2(Waves(q * 1.2 + float2(time * 0.05, 9)), Waves(q * 1.2 + float2(31, -time * 0.04))) * 0.6;
    q += curl;
    float2 fine = float2(Noise3(float3(q * 3.1 + 5, time * 0.12)), Noise3(float3(q * 3.1 + 47, time * 0.11))) - 0.5;
    float a = Fbm3(float3(q * 1.8 + fine * 0.8, time * 0.07));
    float thick = smoothstep(0.24, 0.9, a + 0.12 * wall) * Density * 1.25;
    float3 c = lerp(Deep.rgb, Smoke.rgb, smoothstep(0.35, 0.8, a + curl.x * 0.3));
    float4 gas = float4(c, 1) * saturate(thick);
    float4 all = Over(gas, float4(Back.rgb, 1) * Back.a);
    float line_ = saturate(exp(edge.x / 2) * (0.15 + 0.4 * saturate(-edge.z)));
    return Over(Over(line_, all) * inside, float4(0, 0, 0, shade));
}

//# Heat map | Matter | Slow heat in the colors of a thermal camera
input color Cold = #14206B;
input color Warm = #D32A6A;
input color Hot = #FFC24A;
input float Heat = 0.45 (0 to 1);
input float Rim = 0.6 (0 to 1);
input float Scale = 260 (80 to 900);
input float Speed = 0.5 (0 to 3);
input float Shadow = 0.3 (0 to 1);

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float inside = Cover(edge.x), shade = 0;
    [branch] if (edge.x > -2) { shade = saturate(1 - max(Shape(uv - float2(0, 10) * Unit).x, 0) / 75); shade *= shade * shade * Shadow * 0.55; }
    float2 size = ShapeSize(), q = InShape(uv), p = q * size / Scale;
    // Noise breaks when its numbers are large, so this time turns back softly after some minutes.
    float time = 100 * asin(0.97 * sin(Time * Speed / 100));
    // Warm air goes up in slow bubbles. The body keeps its heat at the edge.
    float air = Noise3(float3(p * 1.3 + float2(0, time * 0.09), time * 0.08));
    air = 0.65 * Noise3(float3(p * 2 + air * 1.7 + float2(0, time * 0.14), time * 0.1 + 9)) + 0.35 * air;
    float lift = 0.5 + 0.5 * sin(q.y * 2.2 + time * 0.25);
    float heat = smoothstep(0.2, 0.85, air) * (0.35 + 0.65 * lift) * (0.25 + Heat) * 1.1 + Rim * (0.75 * exp(edge.x / 9) + 0.32 * exp(edge.x / 38)) * (0.65 + 0.6 * air);
    float x = saturate(heat);
    float3 c = x < 0.25 ? lerp(Cold.rgb * 0.35, Cold.rgb, x * 4) : x < 0.55 ? lerp(Cold.rgb, Warm.rgb, smoothstep(0, 1, (x - 0.25) / 0.3)) : x < 0.85 ? lerp(Warm.rgb, Hot.rgb, (x - 0.55) / 0.3) : lerp(Hot.rgb, 1, (x - 0.85) / 0.15 * 0.8);
    return Over(float4(saturate(Unband(c, uv)), 1) * inside, float4(0, 0, 0, shade));
}

//# Emboss | Matter | The picture itself, pressed in or raised
input choice Relief = Pressed (Pressed, Raised);
input float Depth = 14 (2 to 60);
input float Strength = 0.6 (0 to 1);
input float LightAngle = -60 (-180 to 180);
input color Tint = #1A000000;

float4 Draw(float2 uv)
{
    float3 edge = Shape(uv);
    if (edge.x > 95) return 0;
    float2 size = ShapeSize(), lamp;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float inside = Cover(edge.x), deep = min(Depth, min(size.x, size.y)), t = saturate(1 + edge.x / deep), up = Relief < 0.5 ? -1 : 1;
    float side = dot(edge.yz, lamp) * up, dark, light;
    // Pressed in: the edge near the lamp throws its shadow into the shape. Raised: the shape throws it on the picture.
    float cast = -1000;
    [branch] if (edge.x > -2.5 * deep) cast = Shape(uv + lamp * Unit * deep * 0.8).x;
    if (Relief < 0.5) { cast = saturate(-cast / (deep * 1.6)); cast = (1 - cast) * (1 - cast) * inside * 0.75; }
    else { cast = saturate(1 - max(cast, 0) / (deep * 1.4 + 8)); cast *= cast * (1 - inside) * 0.6 * saturate(1 - edge.x / 90); }
    float wall = t * t * (3 - 2 * t) * inside;
    dark = Strength * saturate(cast + wall * saturate(-side) * 0.55);
    light = Strength * saturate(wall * saturate(side) * 0.4 + exp(-abs(edge.x + 1) / 1.3) * saturate(side + 0.1) * 0.65);
    // Only light and dark go over the picture, so the picture stays as sharp as it is.
    float4 c = Over(float4(0, 0, 0, dark), float4(Tint.rgb, 1) * Tint.a * inside);
    return Over(light, c);
}

//# Blocks | Matter | The shape made of small square blocks
input color Low = #1E4FA8;
input color High = #7FB8FF;
input float Block = 26 (10 to 80);
input float Steps = 4 (1 to 8);
input float Variation = 0.25 (0 to 1);
input float Speed = 0.5 (0 to 3);
input float LightAngle = -60 (-180 to 180);
input float Shadow = 0.4 (0 to 1);

// How high the tower of a cell is, from 0 (no tower) to 1.
float Tower(float2 cell)
{
    float d = Shape((Box.xy + Box.zw) * 0.5 + (cell + 0.5) * Block * Unit).x;
    float n = floor(Steps + 0.5), h = 1 + floor(saturate(-d / (Block * n * 1.05)) * (n - 0.01) + 0.35 * Hash(cell + 7) * Variation * 2);
    return d < 0 ? min(h, n) / n : 0;
}
float4 Draw(float2 uv)
{
    float2 p = (uv - (Box.xy + Box.zw) * 0.5) / Unit / Block, i = floor(p), f = p - i, lamp;
    float room = saturate((92 - Shape(uv).x) / 25);
    if (room <= 0) return 0;
    sincos(LightAngle * PI / 180, lamp.y, lamp.x);
    float h = Tower(i);
    // The towers next to this one, on the side of the lamp. A higher one throws a shadow.
    float2 to = float2(lamp.x < 0 ? -1 : 1, lamp.y < 0 ? -1 : 1), gap = (lamp > 0 ? 1 - f : f) / max(abs(lamp), 0.15);
    float hx = Tower(i + float2(to.x, 0)), hy = Tower(i + float2(0, to.y));
    float2 cast = saturate(((float2(hx, hy) - h) * 1.3 - gap) * 5) * step(0.001, float2(hx, hy));
    float dark = max(cast.x, cast.y);
    if (h <= 0) { return float4(0, 0, 0, dark * Shadow * 0.8 * room); }
    float3 c = lerp(Low.rgb, High.rgb, h * 0.85) * (1 + (Hash(i) - 0.5) * Variation * 0.7 + 0.06 * sin(Time * Speed + Hash(i + 3) * 6.2832));
    // A small bevel on every block.
    float2 o = f - 0.5, a = abs(o);
    float rim = smoothstep(0.36, 0.44, max(a.x, a.y)), side = a.x > a.y ? sign(o.x) * lamp.x : sign(o.y) * lamp.y;
    c *= 1 + rim * side * 0.45 + dot(o, lamp) * 0.12;
    c += rim * saturate(side) * 0.12;
    c *= (1 - 0.55 * dark * Shadow * 1.6) * (1 - 0.5 * smoothstep(0.47, 0.5, max(a.x, a.y)));
    return float4(saturate(c), 1);
}
