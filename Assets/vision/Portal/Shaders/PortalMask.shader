// 傳送門的「窗戶」：不畫任何顏色，只在 Stencil 上做記號。
// 之後只有 Stencil 等於 _StencilRef 的像素，才會畫出傳送門裡的世界。
Shader "Portal/Mask"
{
    Properties
    {
        _StencilRef ("Stencil Ref", Int) = 1
    }

    SubShader
    {
        // 要比桌面、卡片、裡面的世界都早畫，記號才來得及生效。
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

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 frag (Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
