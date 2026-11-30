// 撕紙地形的高度計算（給 Portal/TerrainBake 用）。
// 高度單位：公尺；p = 以傳送窗為中心的卡面座標（公尺）。
//
// 過渡的做法（讓轉變平順）：
// - 顏色在擴散前緣「立刻」換掉（前緣有一道墨線），高度則在前緣「後方」慢慢升起，
//   紙會一層一層疊上去，不會在前緣一口氣冒出好幾層。
// - 新地形是「疊加在沙丘上」的變化量（高山 = 沙丘 + 隆起，峽谷 = 沙丘 + 台地 − 切割），
//   每個位置的高度只會單調地往一個方向變，紙層是從原本的輪廓往外長，不會亂冒斑點。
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

// 高度在前緣後方多寬的範圍內慢慢升起（公尺）
static const float TerrainRiseWidth = 0.028;

// 沙漠：一道一道的沙丘稜線（ridge01 = 稜線的高低，0～1，給高山用）
float DesertHeight (float2 q, float seed, out float ridge01)
{
    float w = PortalFbm(q * 0.45 + seed);
    float ridge = 1.0 - abs(sin(q.x * 1.3 + q.y * 0.55 + w * 5.0));
    ridge01 = ridge * ridge * (0.35 + 0.9 * w) / 1.25;
    return 0.004 + 0.02 * ridge01 * 1.25;
}

// 高山（紅卡）的隆起量：山峰比較容易從原本沙丘高的地方長出來
float MountainUplift (float2 q, float seed, float ridge01)
{
    float m = PortalFbm(q * 0.5 + seed + 11.0);
    float ridged = 1.0 - abs(PortalNoise(q * 1.7 + seed) * 2.0 - 1.0);
    float h = saturate((m - 0.28) * 2.2 + ridge01 * 0.25);
    return 0.034 * h * h * (0.75 + 0.25 * ridged); // 加上沙丘後最高約 5.5cm（最上面那層紙）
}

// 峽谷（黃卡）相對於沙丘的變化量：台地抬高、中間切出梯田狀峽谷，谷底有河
float CanyonDelta (float2 q, float seed, float desert, out float river)
{
    float warp = PortalFbm(q * 0.4 + seed + 23.0);
    float riverX = 1.4 * sin(q.y * 0.4 + seed) + (warp - 0.5) * 2.0;
    float d = abs(q.x - riverX);
    float canyon = 1.0 - smoothstep(0.3, 2.0, d);
    float terraces = floor(canyon * 5.0) / 5.0;
    river = 1.0 - smoothstep(0.12, 0.35, d);
    float target = 0.032 * (1.0 - lerp(canyon, terraces, 0.7) * 0.88) * (0.85 + 0.3 * warp);
    return target - desert;
}

// 從中央擴散出來的範圍。
// colorR / colorY：顏色（前緣立刻換）；riseR / riseY：高度（前緣後方慢慢升起）；band = 前緣那一圈（紙微微翹起）
void TerrainBiomes (float2 p, TerrainInput t,
                    out float colorR, out float colorY, out float riseR, out float riseY, out float band)
{
    float r = length(p);
    float2 dir = p / max(r, 1e-5);
    float n = (PortalFbm(dir * 2.0 + p * 55.0 + 3.0) - 0.5) * 0.02;

    // 剛開始擴散、快要擴散完時都用漸變，不會突然出現或消失
    float startR = smoothstep(0.0, 0.004, t.redFront);
    float startY = smoothstep(0.0, 0.004, t.yellowFront);

    float rr = r + n;
    float ry = r + n * 1.1;
    float cr = smoothstep(t.redFront, t.redFront - 0.003, rr) * startR;
    float cy = smoothstep(t.yellowFront, t.yellowFront - 0.003, ry) * startY;
    float hr = smoothstep(t.redFront, t.redFront - TerrainRiseWidth, rr) * startR;
    float hy = smoothstep(t.yellowFront, t.yellowFront - TerrainRiseWidth, ry) * startY;

    float side = dot(dir, normalize(t.splitDir + 1e-5)) + (PortalFbm(p * 40.0 + 9.0) - 0.5) * 0.5;
    float redSide = smoothstep(-0.08, 0.08, side);
    float sideR = lerp(1.0, redSide, t.split);
    float sideY = lerp(1.0, 1.0 - redSide, t.split);

    colorR = cr * sideR;
    colorY = cy * sideY;
    riseR = hr * sideR;
    riseY = hy * sideY;

    float total = colorR + colorY;
    if (total > 1.0) { colorR /= total; colorY /= total; }

    total = riseR + riseY;
    if (total > 1.0) { riseR /= total; riseY /= total; }

    // 前緣翹起：剛開始和快擴散完時慢慢出現、慢慢平下來
    float endR = smoothstep(t.frontMax, t.frontMax - 0.025, t.redFront);
    float endY = smoothstep(t.frontMax, t.frontMax - 0.025, t.yellowFront);
    float dr = (rr - t.redFront) / 0.008;   // 平方用乘的，不用 pow：pow 遇到負數在某些手機 GPU 上會變成 NaN
    float dy = (ry - t.yellowFront) / 0.008;
    float bandR = exp(-dr * dr) * startR * endR * sideR;
    float bandY = exp(-dy * dy) * startY * endY * sideY;
    band = max(bandR, bandY);
}

// 地形高度：沙漠 + 擴散進來的變化量；中央挖出傳送窗，外圍是撕紙海岸線的圓形小島
// wr / wy 回傳「顏色」用的比例（前緣立刻換色）
float TerrainHeight (float2 p, TerrainInput t, out float wr, out float wy, out float river)
{
    float2 q = p * TerrainFeatureScale;
    float riseR, riseY, band;
    TerrainBiomes(p, t, wr, wy, riseR, riseY, band);

    float ridge01;
    float desert = DesertHeight(q, t.seed, ridge01);
    float h = desert;
    river = 0.0;

    if (riseR > 0.001)
        h += MountainUplift(q, t.seed, ridge01) * riseR;

    if (riseY > 0.001)
    {
        float canyonRiver;
        h += CanyonDelta(q, t.seed, desert, canyonRiver) * riseY;
        river = canyonRiver * riseY;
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
