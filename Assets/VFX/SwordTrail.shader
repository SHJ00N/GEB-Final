Shader "GEB/Sword Trail"
{
    Properties
    {
        _Tint ("Steel tint", Color) = (0.78, 0.79, 0.78, 0.46)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 uv : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, half2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half width = input.uv.x;
                // Soften the rim when the camera sees the ribbon almost edge-on.
                half pixel = min(fwidth(width), 0.3h);
                half veil = smoothstep(0.0h, 0.82h, width);
                half rim = 1.0h - smoothstep(0.0h, 0.075h + pixel, abs(width - 0.92h));
                half mask = (0.65h * veil + 0.35h * rim) * (1.0h - smoothstep(0.92h - pixel, 1.0h, width));
                half3 tint = _Tint.rgb * (0.14h + 0.56h * veil + 0.3h * rim);
                return half4(tint, _Tint.a * input.uv.y * mask);
            }
            ENDHLSL
        }
    }
}
