// 把撕紙地形的高度「烤」進一張圖（RenderTexture），由 PortalStage 在地形有變化時才執行。
// 每層紙只要讀這張圖，不用每個像素重算整座地形，手機才跑得動。
// 輸出：R = 高度 / _MaxHeight，G = 高山比例，B = 峽谷比例，A = 河流
// 頂點位置直接用 UV 算（不靠攝影機矩陣），所以用 GL 畫一個 0～1 的方形就能填滿整張圖。
Shader "Hidden/Portal/TerrainBake"
{
    Properties
    {
        _Size ("Terrain Size (m)", Float) = 0.32
        _MaxHeight ("Max Height (m)", Float) = 0.055
        _Seed ("Seed", Float) = 1
        _HoleRadius ("Window Radius (m)", Float) = 0.016
        _CraterWidth ("Crater Slope Width (m)", Float) = 0.016
        _IslandRadius ("Island Radius (m)", Float) = 0.13
        _RedFront ("Mountain Front (m)", Float) = 0
        _YellowFront ("Canyon Front (m)", Float) = 0
        _FrontMax ("Front Max (m)", Float) = 0.16
        _Split ("Split", Float) = 0
        _SplitDir ("Split Dir", Vector) = (1, 0, 0, 0)
    }

    SubShader
    {
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PortalTerrain.hlsl"

            float _Size;
            float _MaxHeight;
            float _Seed;
            float _HoleRadius;
            float _CraterWidth;
            float _IslandRadius;
            float _RedFront;
            float _YellowFront;
            float _FrontMax;
            float _Split;
            float4 _SplitDir;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                float2 clip = input.uv * 2.0 - 1.0;
                #if UNITY_UV_STARTS_AT_TOP
                clip.y = -clip.y; // 讓寫進去的位置跟之後用 UV 讀出來的位置一致
                #endif
                output.positionCS = float4(clip, 0.5, 1.0);
                output.uv = input.uv;
                return output;
            }

            float4 frag (Varyings input) : SV_Target
            {
                TerrainInput t;
                t.seed = _Seed;
                t.holeRadius = _HoleRadius;
                t.craterWidth = _CraterWidth;
                t.islandRadius = _IslandRadius;
                t.redFront = _RedFront;
                t.yellowFront = _YellowFront;
                t.frontMax = _FrontMax;
                t.split = _Split;
                t.splitDir = _SplitDir.xy;

                float2 p = (input.uv - 0.5) * _Size;
                float wr, wy, river;
                float h = TerrainHeight(p, t, wr, wy, river);
                return float4(saturate(h / _MaxHeight), wr, wy, river);
            }
            ENDHLSL
        }
    }
}
