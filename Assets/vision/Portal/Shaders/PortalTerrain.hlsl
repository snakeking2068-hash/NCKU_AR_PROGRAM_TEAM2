// 撕紙地形的高度計算（給 Portal/TerrainBake 用）。
// 高度單位：公尺；p = 以傳送窗為中心的卡面座標（公尺）。
#ifndef PORTAL_TERRAIN_INCLUDED
#define PORTAL_TERRAIN_INCLUDED

#include "PortalCommon.hlsl"

struct TerrainInput
{
    float seed;
    float holeRadius;
    float craterWidth;
    float islandRadius;
    float redFront;      // 高山擴散到的半徑
    float yellowFront;   // 峽谷擴散到的半徑
    float frontMax;      // 擴散到最外圈的半徑
    float split;         // 兩種地形各占一邊的程度
    float2 splitDir;     // 紅色那一邊的方向
};

// 地圖座標：1 單位約 3.6cm
static const float TerrainFeatureScale = 28.0;

// 沙漠：一道一道的沙丘稜線
float DesertHeight (float2 q, float seed)
{
    float w = PortalFbm(q * 0.45 + seed);
    float ridge = 1.0 - abs(sin(q.x * 1.3 + q.y * 0.55 + w * 5.0));
    return 0.004 + 0.02 * ridge * ridge * (0.35 + 0.9 * w);
}

// 高山（紅卡）：高聳、不規則的山峰
float MountainHeight (float2 q, float seed)
{
    float m = PortalFbm(q * 0.5 + seed + 11.0);
    float ridged = 1.0 - abs(PortalNoise(q * 1.7 + seed) * 2.0 - 1.0);
    float h = saturate((m - 0.28) * 2.2);
    return 0.005 + 0.05 * h * h * (0.75 + 0.25 * ridged);
}

// 峽谷（黃卡）：平頂台地中間切出一條蜿蜒的梯田狀峽谷，谷底有河
float CanyonHeight (float2 q, float seed, out float river)
{
    float warp = PortalFbm(q * 0.4 + seed + 23.0);
    float riverX = 1.4 * sin(q.y * 0.4 + seed) + (warp - 0.5) * 2.0;
    float d = abs(q.x - riverX);
    float canyon = 1.0 - smoothstep(0.3, 2.0, d);
    float terraces = floor(canyon * 5.0) / 5.0;
    river = 1.0 - smoothstep(0.12, 0.35, d);
    return 0.032 * (1.0 - lerp(canyon, terraces, 0.7) * 0.88) * (0.85 + 0.3 * warp);
}

// 從中央擴散出來的範圍（wr = 高山、wy = 峽谷），band = 擴散前緣那一圈（紙會微微翹起）
void TerrainBiomes (float2 p, TerrainInput t, out float wr, out float wy, out float band)
{
    float r = length(p);
    float2 dir = p / max(r, 1e-5);
    float n = (PortalFbm(dir * 2.0 + p * 55.0 + 3.0) - 0.5) * 0.02;

    float fr = smoothstep(t.redFront, t.redFront - 0.003, r + n) * step(0.0005, t.redFront);
    float fy = smoothstep(t.yellowFront, t.yellowFront - 0.003, r + n * 1.1) * step(0.0005, t.yellowFront);

    float side = dot(dir, normalize(t.splitDir + 1e-5)) + (PortalFbm(p * 40.0 + 9.0) - 0.5) * 0.5;
    float redSide = smoothstep(-0.08, 0.08, side);

    wr = fr * lerp(1.0, redSide, t.split);
    wy = fy * lerp(1.0, 1.0 - redSide, t.split);

    float total = wr + wy;
    if (total > 1.0)
    {
        wr /= total;
        wy /= total;
    }

    // 前緣還在移動時才翹起（擴散到最外圈就平下來）
    // （平方用乘的，不用 pow：pow 遇到負數在某些手機 GPU 上會變成 NaN）
    float dr = (r + n - t.redFront) / 0.008;
    float dy = (r + n - t.yellowFront) / 0.008;
    float bandR = exp(-dr * dr) * step(0.0005, t.redFront) * step(t.redFront, t.frontMax - 0.004);
    float bandY = exp(-dy * dy) * step(0.0005, t.yellowFront) * step(t.yellowFront, t.frontMax - 0.004);
    band = max(bandR * lerp(1.0, redSide, t.split), bandY * lerp(1.0, 1.0 - redSide, t.split));
}

// 地形高度：沙漠 + 擴散進來的地形；中央挖出傳送窗，外圍是撕紙海岸線的圓形小島
float TerrainHeight (float2 p, TerrainInput t, out float wr, out float wy, out float river)
{
    float2 q = p * TerrainFeatureScale;
    float band;
    TerrainBiomes(p, t, wr, wy, band);

    float h = DesertHeight(q, t.seed) * (1.0 - wr - wy);
    river = 0.0;

    if (wr > 0.001)
        h += MountainHeight(q, t.seed) * wr;

    if (wy > 0.001)
    {
        h += CanyonHeight(q, t.seed, river) * wy;
        river *= wy;
    }

    h += 0.004 * band;

    // 傳送窗周圍往下凹；最底下那層紙剛好在窗口邊緣撕開，跟傳送窗的遮罩對齊
    float r = length(p);
    float2 dir = p / max(r, 1e-5);
    float craterR = PortalTornRadius(p, t.holeRadius, 0.003, t.seed);
    h = max(h * smoothstep(craterR, craterR + t.craterWidth, r), 0.003) * step(craterR, r);

    // 撕紙海岸線：圓形但不規則
    float coastR = t.islandRadius + (PortalFbm(dir * 3.0 + t.seed * 1.7) - 0.5) * 0.04
                 + (PortalNoise(p * 120.0 + t.seed) - 0.5) * 0.004;
    return h * smoothstep(coastR, coastR - 0.035, r);
}

#endif
