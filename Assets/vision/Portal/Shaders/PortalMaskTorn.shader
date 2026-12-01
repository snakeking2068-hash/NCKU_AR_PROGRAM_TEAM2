// 圓形、手撕邊緣的傳送窗：不畫顏色，只在 Stencil 上做記號（跟 Portal/Mask 一樣），
// 但只有撕開的圓形範圍內才做記號。邊緣的撕痕跟周圍撕紙地形的窗口對齊。
Shader "Portal/MaskTorn"
{
    Properties
    {
        _Size ("Quad Size (m)", Float) = 0.04
        _Radius ("Hole Radius (m)", Float) = 0.013
        _Tear ("Tear Roughness (m)", Float) = 0.0025
        _Seed ("Seed", Float) = 1
        _StencilRef ("Stencil Ref", Int) = 1
    }

    SubShader
    {
        // 要比地形、卡片、裡面的世界都早畫，記號才來得及生效。
        Tags { "Queue" = "Geometry-10" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            ColorMask 0
            ZWrite Off
            Cull Off

            Stencil
            {
                Ref [_StencilRef]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PortalCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Size;
                float _Radius;
                float _Tear;
                float _Seed;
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
                float2 p = (input.uv - 0.5) * _Size;
                clip(PortalTornRadius(p, _Radius, _Tear, _Seed) - length(p));
                return 0;
            }
            ENDHLSL
        }
    }
}
