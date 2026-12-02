// 撕紙地形的一層紙：放在固定高度 _Level，只畫「地形高度 > _Level」的地方，
// 所以越高的層越小，疊起來就是一座地形（像等高線模型）。
//
// 地形高度由 PortalStage 先「烤」進 _TerrainTex（Hidden/Portal/TerrainBake），這裡只讀圖：
//   R = 高度 / _MaxHeight，G = 高山（紅）比例，B = 峽谷（黃）比例，A = 河流
// 鳥群的影子由 PortalStage 畫進 _BirdShadowTex。
// _IsSea = 1 的那一層是海（藍卡）：反過來畫在「低於海平面」的地方。
Shader "Portal/PaperTerrain"
{
    Properties
    {
        [NoScaleOffset] _TerrainTex ("Terrain Height (baked)", 2D) = "black" {}
        [NoScaleOffset] _BirdShadowTex ("Bird Shadows", 2D) = "black" {}
        _Size ("Quad Size (m)", Float) = 0.32
        _Level ("Layer Height (m)", Float) = 0.003
        _LayerStep ("Height Between Layers (m)", Float) = 0.0025
        _MaxHeight ("Max Terrain Height (m)", Float) = 0.055
        _LightOffset ("Light Offset (uv)", Vector) = (0.008, 0.011, 0, 0)
        _SeaLevel ("Sea Level (m)", Float) = -1
        [Toggle] _IsSea ("Is Sea Layer", Float) = 0
        _InkColor ("Ink Color", Color) = (0.08, 0.07, 0.06, 1)
        _FiberColor ("Torn Edge Fiber Color", Color) = (0.99, 0.97, 0.92, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PortalCommon.hlsl"

            TEXTURE2D(_TerrainTex);
            SAMPLER(sampler_TerrainTex);
            TEXTURE2D(_BirdShadowTex);
            SAMPLER(sampler_BirdShadowTex);

            CBUFFER_START(UnityPerMaterial)
                float _Size;
                float _Level;
                float _LayerStep;
                float _MaxHeight;
                float4 _LightOffset;
                float _SeaLevel;
                float _IsSea;
                half4 _InkColor;
                half4 _FiberColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float4 Terrain (float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_TerrainTex, sampler_TerrainTex, uv, 0);
            }

            half4 frag (Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 p = (uv - 0.5) * _Size;          // 公尺，原點在傳送窗中心
                float2 s = float2(_Level * 1000.0, _Level * 730.0);

                float4 terrain = Terrain(uv);
                float h = terrain.r * _MaxHeight;
                float wr = terrain.g;
                float wy = terrain.b;
                float river = terrain.a;

                // 每層紙的撕痕都不一樣
                float tear = (PortalFbm(p * 150.0 + s) - 0.5) * 0.0016 + (PortalNoise(p * 900.0 + s) - 0.5) * 0.0007;
                float hn = h + tear;
                float grain = PortalGrain(p + s);
                float birdShadow = SAMPLE_TEXTURE2D_LOD(_BirdShadowTex, sampler_BirdShadowTex, uv, 0).r;

                // ---------------- 海（藍卡）：島上低於海平面的地方鋪一張藍色的紙
                if (_IsSea > 0.5)
                {
                    clip(h - 0.0008);          // 傳送窗裡、島外面都不畫
                    clip(_SeaLevel - hn);

                    float2 q = p * 40.0;
                    float waves = PortalIsoLine(q.y * 2.0 + sin(q.x * 1.5 + _Time.y * 0.8) * 0.3 + _Time.y * 0.2, 1.0);
                    half3 sea = lerp(half3(0.14, 0.3, 0.9), half3(0.93, 0.9, 0.82), waves * 0.7);
                    float foam = 1.0 - smoothstep(0.0, 0.0015, _SeaLevel - hn); // 岸邊的白色浪花
                    sea = lerp(sea, _FiberColor.rgb, foam);
                    sea *= 1.0 - saturate(birdShadow) * 0.3;
                    return half4(sea * (0.92 + 0.08 * grain), 1.0);
                }

                clip(hn - _Level);

                // ---------------- 紙的顏色：越高越接近主色
                float t = saturate(_Level / _MaxHeight);
                float parity = frac(_Level / _LayerStep * 0.5 + 0.25) < 0.5 ? 1.0 : 0.94; // 相鄰兩層深淺不同

                half3 desert = lerp(half3(0.95, 0.88, 0.74), half3(1.0, 0.45, 0.1), pow(saturate(t * 1.8), 0.8));
                half3 mountain = lerp(half3(0.95, 0.8, 0.76), half3(0.84, 0.08, 0.06), saturate(t * 1.4));
                mountain = lerp(mountain, half3(0.96, 0.94, 0.9), smoothstep(0.8, 0.86, t)); // 山頂積雪（紅卡的雪山）
                half3 canyon = lerp(half3(0.9, 0.84, 0.66), half3(0.98, 0.75, 0.12), saturate(t * 2.2));
                canyon *= parity < 1.0 ? 0.88 : 1.0; // 峽谷的岩層條紋

                half3 color = desert * (1.0 - wr - wy) + mountain * wr + canyon * wy;
                color *= parity;

                // 峽谷谷底的河
                float2 q = p * 40.0;
                float flow = PortalIsoLine(q.x * 1.5 + q.y * 0.6 - _Time.y * 0.3, 1.0);
                half3 water = lerp(half3(0.16, 0.36, 0.9), half3(0.9, 0.93, 0.98), flow * 0.5);
                color = lerp(color, water, smoothstep(0.45, 0.75, river));

                // 紙面淡淡的版畫線條
                float lines = PortalIsoLine(PortalFbm(p * 60.0 + s) * 6.0, 1.0);
                color = lerp(color, _InkColor.rgb, lines * 0.16);

                // 擴散前緣：一道墨線（正在被改變的那一圈）
                float front = saturate(max(wr * (1.0 - wr), wy * (1.0 - wy)) * 4.0);
                color = lerp(color, _InkColor.rgb, smoothstep(0.55, 0.9, front) * 0.7);

                // 上一層紙投下的影子：往光源方向看一點，那裡如果有更高的紙，這裡就在陰影裡
                float hs = Terrain(uv + _LightOffset.xy).r * _MaxHeight;
                float shadow = smoothstep(_Level + _LayerStep * 0.8, _Level + _LayerStep * 1.4, hs);
                color *= lerp(1.0, 0.68, shadow);

                // 靠近上一層紙邊緣的地方比較暗（紙和紙之間的縫）
                float crease = smoothstep(_Level + _LayerStep * 0.45, _Level + _LayerStep * 0.98, h);
                color *= 1.0 - crease * 0.18;

                // 鳥群的影子
                color *= 1.0 - saturate(birdShadow) * 0.35;

                // 低處稍微暗一點
                color *= 0.86 + 0.14 * saturate(t * 1.6);

                // 撕開的邊緣：最外面是白色紙纖維，裡面一條暗線是紙的厚度（斷面）
                float edge = hn - _Level;
                float fiberWidth = 0.00025 + 0.0002 * PortalNoise(p * 900.0 + s);
                float fiber = 1.0 - smoothstep(fiberWidth * 0.5, fiberWidth, edge);
                float thickness = (1.0 - smoothstep(fiberWidth, fiberWidth + 0.0004, edge)) * (1.0 - fiber);
                color *= 1.0 - thickness * 0.45;
                color = lerp(color, _FiberColor.rgb, fiber);

                color *= 0.92 + 0.08 * grain;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
