// 傳送門最底部的「版畫地形圖」：米色紙 + 黑墨等高線，風格跟同學的卡片一樣。
// 地形會隨著飛進來的鳥群「長出來」（由 PortalStage 控制下面三個數值，0～1）：
//   _RedAmount    紅卡鳥群（高山）：隆起山峰，紅色填色 + 紅太陽
//   _YellowAmount 黃卡鳥群（峽谷）：切出蜿蜒峽谷，黃色岩層條紋
//   _BlueAmount   藍卡靠近（海岸）：水位上升，低處被藍色海水淹沒
// 原本的橘色舞台是沙丘紋路。只在洞口範圍內（Stencil）才畫。
Shader "Portal/TopoFloor"
{
    Properties
    {
        _PaperColor ("Paper Color", Color) = (0.93, 0.89, 0.8, 1)
        _InkColor ("Ink Color", Color) = (0.08, 0.07, 0.06, 1)
        _BaseColor ("Stage Color (Orange)", Color) = (1, 0.42, 0.08, 1)
        _RedColor ("Mountain Color (Red)", Color) = (0.9, 0.1, 0.08, 1)
        _YellowColor ("Canyon Color (Yellow)", Color) = (0.98, 0.78, 0.15, 1)
        _BlueColor ("Sea Color (Blue)", Color) = (0.12, 0.3, 0.95, 1)
        _Size ("Quad Size (m)", Float) = 1
        _MapScale ("Map Scale (features per m)", Float) = 30
        _RedAmount ("Mountains", Range(0, 1)) = 0
        _YellowAmount ("Canyon", Range(0, 1)) = 0
        _BlueAmount ("Sea", Range(0, 1)) = 0
        _Shade ("Shade", Range(0, 1)) = 0.9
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
                half4 _BaseColor;
                half4 _RedColor;
                half4 _YellowColor;
                half4 _BlueColor;
                float _Size;
                float _MapScale;
                float _RedAmount;
                float _YellowAmount;
                float _BlueAmount;
                float _Shade;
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

            float Peak (float2 q, float2 center, float radius)
            {
                float2 d = (q - center) / radius;
                return exp(-dot(d, d));
            }

            half4 frag (Varyings input) : SV_Target
            {
                float2 p = (input.uv - 0.5) * _Size; // 公尺，原點在洞口正下方
                float2 q = p * _MapScale;            // 地圖座標，1 單位約 3cm

                float warp = PortalFbm(q * 0.7 + 3.1);

                // ---- 橘：沙丘（基本地形，一直都在）
                float dunes = 0.18 * sin(q.x * 2.4 + q.y * 0.6 + warp * 4.0) + 0.35 * warp;

                // ---- 紅：高山（幾座山峰，加上雜訊讓稜線不規則）
                float ridges = Peak(q, float2(-0.7, 0.4), 0.75) * 1.0
                             + Peak(q, float2(0.6, 0.65), 0.55) * 0.8
                             + Peak(q, float2(0.15, -0.75), 0.6) * 0.9;
                float mountain = ridges * (0.75 + 0.5 * PortalFbm(q * 1.6 + 7.0)) * 2.4 * _RedAmount;

                // ---- 黃：峽谷（一條蜿蜒的河谷，梯田狀的岩層）
                float river = 0.45 * sin(q.y * 1.4 + 0.8) + 0.25 * (warp - 0.5);
                float canyonDist = abs(q.x - river);
                float canyon = 1.0 - smoothstep(0.05, 0.75, canyonDist);
                float terraces = floor(canyon * 5.0) / 5.0;
                float carve = lerp(canyon, terraces, 0.6) * 1.4 * _YellowAmount;

                float height = dunes + mountain - carve;

                // ---- 藍：海水（水位從很低慢慢升上來）
                float seaLevel = lerp(-1.6, 0.12, _BlueAmount);
                float sea = smoothstep(seaLevel + 0.02, seaLevel - 0.02, height) * step(0.001, _BlueAmount);

                // ---- 上色
                float grain = PortalGrain(p);
                half3 color = _PaperColor.rgb;

                // 橘色沙丘：用沙丘紋路的明暗決定填色深淺，像版畫的色塊
                float duneTone = smoothstep(-0.1, 0.35, dunes);
                color = lerp(color, _BaseColor.rgb, 0.35 + 0.35 * duneTone);

                // 紅色山：越高越紅
                color = lerp(color, _RedColor.rgb, saturate(mountain * 0.9));

                // 黃色峽谷：岩層條紋
                float strata = 0.5 + 0.5 * sin(canyon * 40.0 + warp * 6.0);
                color = lerp(color, _YellowColor.rgb * (0.75 + 0.25 * strata), saturate(carve * 1.6));

                // 墨線：等高線（每 5 條粗一點）
                float contour = PortalIsoLine(height * 7.0, 1.0);
                float major = PortalIsoLine(height * 7.0 / 5.0, 1.8);
                color = lerp(color, _InkColor.rgb, saturate(max(contour * 0.75, major)));

                // 峽谷河道：一條黑色的河
                float riverLine = 1.0 - smoothstep(0.02, 0.05, canyonDist);
                color = lerp(color, _InkColor.rgb, riverLine * _YellowAmount);

                // 海：藍色 + 會流動的波浪橫紋
                float waves = PortalIsoLine(q.y * 3.0 + sin(q.x * 2.0 + _Time.y * 0.8) * 0.25 + _Time.y * 0.15, 1.0);
                half3 seaColor = lerp(_BlueColor.rgb, _PaperColor.rgb, waves * 0.6);
                color = lerp(color, seaColor, sea);

                // 海岸線：白色浪花
                float shore = sea * (1.0 - smoothstep(0.0, 0.06, seaLevel - height));
                color = lerp(color, _PaperColor.rgb, shore * 0.8);

                // 紅太陽：紅卡鳥群進來後慢慢出現（呼應紅卡右上角的紅太陽）
                float sunRadius = 0.32 * _RedAmount;
                float sunDist = length(q - float2(0.65, -0.6));
                float sun = 1.0 - smoothstep(sunRadius - 0.02, sunRadius, sunDist);
                float sunRim = 1.0 - smoothstep(0.0, 0.03, abs(sunDist - sunRadius));
                color = lerp(color, _RedColor.rgb, sun * (1.0 - sea));
                color = lerp(color, _InkColor.rgb, sunRim * step(0.01, _RedAmount) * 0.8);

                color *= (0.9 + 0.1 * grain) * _Shade;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
