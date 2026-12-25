// The backgrounds that a new library starts with. A line "//# Name | Category | note" starts each one.

//# Aurora | Background | Slow curtains of light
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

//# Light rays | Background | Soft rays from above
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
    float dust = smoothstep(0.10, 0.0, length(frac(d) - 0.2 - 0.6 * float2(Hash(floor(d)), Hash(floor(d) + 7.3)))) * step(0.82, Hash(floor(d) + 3.1));
    c += Light.rgb * dust * beam * 0.8;
    c += (Hash(uv * Size + frac(Time)) - 0.5) / 128;
    return float4(saturate(c), 1);
}

//# Bokeh | Background | Drifting out-of-focus lights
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
                float2 at = cell + 0.5 + 0.35 * float2(sin(t * 0.5 + who * 6.3), cos(t * 0.4 + who * 9.1));
                float radius = (0.22 + 0.55 * Hash(cell + 2.7)) * (0.4 + LightSize);
                float d = length(p - at) / radius;
                float disc = smoothstep(1, 0.86, d) * (0.45 + 0.55 * smoothstep(0.55, 0.95, d));
                float pulse = 0.6 + 0.4 * sin(t * 1.3 + who * 40);
                c += lerp(Warm.rgb, Cool.rgb, step(0.5, Hash(cell + 9.4))) * disc * pulse * step(1 - Amount, who) * (0.34 - layer * 0.08);
            }
    }
    return float4(saturate(c), 1);
}

//# Waves | Background | Calm lines along the lower third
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
