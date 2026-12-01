// 傳送門裡的一層「撕紙」：一大張紙，中間撕出一個不規則的方形開口，
// 開口邊緣有白色的紙纖維，紙面上有版畫風格的等高線。
// 好幾層疊在不同深度，從洞口往下看就像一個立體的紙雕隧道。只在洞口範圍內（Stencil）才畫。
Shader "Portal/PaperLayer"
{
    Properties
    {
        _PaperColor ("Paper Color", Color) = (0.93, 0.89, 0.8, 1)
        _InkColor ("Ink Color", Color) = (0.08, 0.07, 0.06, 1)
        _FiberColor ("Torn Edge Fiber Color", Color) = (0.98, 0.96, 0.9, 1)
        _Size ("Quad Size (m)", Float) = 0.3
        _Opening ("Opening Size (m)", Float) = 0.045
        _Tear ("Tear Roughness (m)", Float) = 0.004
        _Seed ("Seed", Float) = 1
        _LineDensity ("Contour Line Density", Float) = 40
        _LineAmount ("Contour Line Amount", Range(0, 1)) = 0.6
        _Shade ("Shade (darker when deeper)", Range(0, 1)) = 1
        [Toggle] _Round ("Round Opening", Float) = 0
        _StencilRef ("Stencil Ref", Int) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Cull Off

            Stencil
            {
                Ref [_StencilRef]
                Comp Equal
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PortalCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _PaperColor;
                half4 _InkColor;
                half4 _FiberColor;
                float _Size;
                float _Opening;
                float _Tear;
                float _Seed;
                float _LineDensity;
                float _LineAmount;
                float _Shade;
                float _Round;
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
                float2 p = (input.uv - 0.5) * _Size; // 公尺，原點在洞口中心
                float2 s = float2(_Seed * 3.7, _Seed * 1.3);

                // 撕開的方形開口：方形距離 + 大小兩層雜訊，讓邊緣像手撕的紙。
                float tear = (PortalFbm(p * 160.0 + s) - 0.5) * _Tear
                           + (PortalNoise(p * 1400.0 + s) - 0.5) * _Tear * 0.35;
                float d = _Round > 0.5
                    ? length(p) - PortalTornRadius(p, _Opening * 0.5, _Tear, _Seed) + tear * 0.3
                    : max(abs(p.x), abs(p.y)) - _Opening * 0.5 + tear;

                clip(d);

                // 紙面：底色 + 顆粒 + 等高線
                float grain = PortalGrain(p + s);
                half3 color = _PaperColor.rgb * (0.9 + 0.1 * grain);

                float height = PortalFbm(p * 30.0 + s) * _LineDensity * 0.15;
                float lines = PortalIsoLine(height, 1.1) * _LineAmount;
                color = lerp(color, _InkColor.rgb, lines);

                // 開口邊緣：白色紙纖維，外圍一圈淡淡的墨色，像紙的斷面。
                float fiberWidth = 0.0009 + 0.0006 * PortalNoise(p * 900.0 + s);
                float fiber = 1.0 - smoothstep(fiberWidth * 0.6, fiberWidth, d);
                float rim = (1.0 - smoothstep(fiberWidth, fiberWidth + 0.0025, d)) * (1.0 - fiber);
                color = lerp(color, color * 0.75, rim * 0.6);
                color = lerp(color, _FiberColor.rgb, fiber);

                return half4(color * _Shade, 1.0);
            }
            ENDHLSL
        }
    }
}
