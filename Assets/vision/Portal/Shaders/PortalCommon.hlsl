// 傳送門 Shader 共用的雜訊函式。
#ifndef PORTAL_COMMON_INCLUDED
#define PORTAL_COMMON_INCLUDED

float PortalHash (float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float PortalNoise (float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = PortalHash(i);
    float b = PortalHash(i + float2(1, 0));
    float c = PortalHash(i + float2(0, 1));
    float d = PortalHash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float PortalFbm (float2 p)
{
    float v = 0.0;
    float amp = 0.5;

    for (int k = 0; k < 4; k++)
    {
        v += PortalNoise(p) * amp;
        p = p * 2.03 + 17.1;
        amp *= 0.5;
    }

    return v;
}

// 等高線：value 每隔 1 畫一條線，寬度用螢幕像素計算，遠近都一樣細。回傳 0～1（1 = 在線上）。
float PortalIsoLine (float value, float widthPixels)
{
    float w = max(fwidth(value), 1e-5) * widthPixels;
    float d = abs(frac(value - 0.5) - 0.5);
    return 1.0 - smoothstep(0.0, w, d);
}

// 紙張顆粒感。
float PortalGrain (float2 p)
{
    return PortalNoise(p * 2200.0) * 0.6 + PortalNoise(p * 700.0) * 0.4;
}

// 手撕的圓：依方向加上雜訊的半徑。傳送窗、隧道的圓形開口都用這個，形狀才會對齊。
float PortalTornRadius (float2 p, float radius, float tear, float seed)
{
    float2 dir = p / max(length(p), 1e-5);
    return radius + (PortalFbm(dir * 2.5 + seed * 7.3) - 0.5) * tear * 2.0;
}

#endif
