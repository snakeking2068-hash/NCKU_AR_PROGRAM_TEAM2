// 傳送門「裡面」的環境：洞壁和天空。只在 Stencil 等於 _StencilRef（洞口範圍）的地方才畫。
// _Radial = 0：沿 UV 的 y 方向漸層（洞壁，上亮下暗）
// _Radial = 1：從中心往外的放射漸層，再加上會飄動的雲（天空）
Shader "Portal/Inside"
{
    Properties
    {
        _TopColor ("Top / Center Color", Color) = (0.85, 0.93, 1, 1)
        _BottomColor ("Bottom / Edge Color", Color) = (0.25, 0.5, 0.9, 1)
        [Toggle] _Radial ("Radial Gradient (Sky)", Float) = 0
        _CloudColor ("Cloud Color", Color) = (1, 1, 1, 1)
        _CloudAmount ("Cloud Amount", Range(0, 1)) = 0
        _CloudScale ("Cloud Scale", Float) = 6
        _CloudSpeed ("Cloud Speed", Float) = 0.02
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

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _BottomColor;
                float _Radial;
                half4 _CloudColor;
                float _CloudAmount;
                float _CloudScale;
                float _CloudSpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            float hash (float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float noise (float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash(i);
                float b = hash(i + float2(1, 0));
                float c = hash(i + float2(0, 1));
                float d = hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm (float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 4; k++)
                {
                    v += noise(p) * amp;
                    p *= 2.03;
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float linearT = input.uv.y;
                float radialT = saturate(1.0 - length(input.uv - 0.5) * 2.0);
                float t = lerp(linearT, radialT, _Radial);
                half4 color = lerp(_BottomColor, _TopColor, t);

                if (_CloudAmount > 0.001)
                {
                    float2 p = input.uv * _CloudScale + _Time.y * _CloudSpeed * float2(1.0, 0.6);
                    float n = fbm(p);
                    float cloud = smoothstep(1.0 - _CloudAmount, 1.0 - _CloudAmount + 0.25, n);
                    color = lerp(color, _CloudColor, cloud * 0.85);
                }

                return color;
            }
            ENDHLSL
        }
    }
}
