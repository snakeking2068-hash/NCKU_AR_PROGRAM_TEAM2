// 撕紙的海（藍卡靠近時出現）。風格參考藍卡的浮世繪巨浪：
// - 小島外圍先出現一圈海，從海岸往外擴大（_OceanRadius），外緣是撕紙邊
// - 水位（_SeaLevel）上升時，淹過島上的低處
// - 依深度分成幾層深淺不同的藍色紙，層和層之間是撕開的白色紙纖維（越深越藍）
// - 岸邊有會呼吸的白色浪花（海面本身不畫平面的浪紋，只保留撕紙邊緣的層次）
// 地形高度讀 PortalStage 烤好的 _TerrainTex（跟撕紙地形同一張）。
Shader "Portal/PaperSea"
{
    Properties
    {
        [NoScaleOffset] _TerrainTex ("Terrain Height (baked)", 2D) = "black" {}
        [NoScaleOffset] _BirdShadowTex ("Bird Shadows", 2D) = "black" {}
        _Size ("Sea Quad Size (m)", Float) = 0.48
        _TerrainSize ("Terrain Size (m)", Float) = 0.32
        _MaxHeight ("Max Terrain Height (m)", Float) = 0.055
        _SeaLevel ("Sea Level (m)", Float) = 0.004
        _OceanRadius ("Ocean Radius (m)", Float) = 0.2
        _HoleRadius ("Window Radius (m)", Float) = 0.016
        _BandDepth ("Depth Per Color Band (m)", Float) = 0.0025
        _ShallowColor ("Shallow", Color) = (0.62, 0.8, 0.98, 1)
        _MidColor ("Mid", Color) = (0.32, 0.56, 0.95, 1)
        _DeepColor ("Deep", Color) = (0.13, 0.3, 0.86, 1)
        _AbyssColor ("Abyss", Color) = (0.07, 0.16, 0.55, 1)
        _FoamColor ("Foam / Fiber", Color) = (0.97, 0.97, 0.94, 1)
        _InkColor ("Ink", Color) = (0.05, 0.08, 0.2, 1)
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
                float _TerrainSize;
                float _MaxHeight;
                float _SeaLevel;
                float _OceanRadius;
                float _HoleRadius;
                float _BandDepth;
                half4 _ShallowColor;
                half4 _MidColor;
                half4 _DeepColor;
                half4 _AbyssColor;
                half4 _FoamColor;
                half4 _InkColor;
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

            half4 frag (Varyings input) : SV_Target
            {
                float2 p = (input.uv - 0.5) * _Size;     // 公尺，原點在傳送窗中心
                float r = length(p);
                float2 dir = p / max(r, 1e-5);
                float time = _Time.y;

                // 地形高度（海比地形紙大，超出地形圖的地方高度是 0 = 大海）
                float2 terrainUv = p / _TerrainSize + 0.5;
                float inside = step(0.0, terrainUv.x) * step(terrainUv.x, 1.0) * step(0.0, terrainUv.y) * step(terrainUv.y, 1.0);
                float h = SAMPLE_TEXTURE2D_LOD(_TerrainTex, sampler_TerrainTex, saturate(terrainUv), 0).r * _MaxHeight * inside;

                // 海的外緣：撕紙邊的圓
                float oceanR = _OceanRadius + (PortalFbm(dir * 3.0 + 5.0) - 0.5) * 0.035
                             + (PortalNoise(p * 140.0) - 0.5) * 0.003;
                clip(oceanR - r);

                // 傳送窗不要淹
                clip(r - (_HoleRadius + 0.004));

                // 浪花會呼吸：水位微微漲退，岸線跟著進退
                float breathe = sin(time * 1.6 + r * 90.0) * 0.00035;
                float tear = (PortalFbm(p * 150.0) - 0.5) * 0.0012;
                float depth = _SeaLevel + breathe - (h + tear);
                clip(depth);

                // 深度分層：越往外海越深（就算地形高度都是 0）
                float offshore = max(0.0, r - _OceanRadius * 0.55) * 0.06;
                float bands = (depth + offshore) / _BandDepth + (PortalFbm(p * 60.0 + 2.0) - 0.5) * 0.6;
                float band = floor(bands);

                half3 color = band < 1.0 ? _ShallowColor.rgb
                            : band < 2.0 ? _MidColor.rgb
                            : band < 3.0 ? _DeepColor.rgb
                            : _AbyssColor.rgb;

                // 色層之間撕開的白色紙纖維
                float bandEdge = PortalIsoLine(bands + 0.5, 1.3) * step(0.5, bands);
                color = lerp(color, _FoamColor.rgb, bandEdge * 0.85);

                // 岸邊的浪花：白色，外面一條墨線
                float foamWidth = 0.0011 + 0.0006 * PortalNoise(p * 400.0 + time);
                float foam = 1.0 - smoothstep(foamWidth * 0.5, foamWidth, depth);
                float shoreInk = (1.0 - smoothstep(foamWidth, foamWidth + 0.0005, depth)) * (1.0 - foam);
                color = lerp(color, _InkColor.rgb, shoreInk * 0.5);
                color = lerp(color, _FoamColor.rgb, foam);

                // 外海邊緣的紙纖維
                float rimFiber = 1.0 - smoothstep(0.0008, 0.0016, oceanR - r);
                color = lerp(color, _FoamColor.rgb, rimFiber);

                // 鳥群的影子
                float birdShadow = SAMPLE_TEXTURE2D_LOD(_BirdShadowTex, sampler_BirdShadowTex, saturate(terrainUv), 0).r * inside;
                color *= 1.0 - saturate(birdShadow) * 0.3;

                color *= 0.93 + 0.07 * PortalGrain(p);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
