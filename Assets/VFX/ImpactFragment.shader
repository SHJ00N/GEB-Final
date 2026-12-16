Shader "GEB/Impact Fragment"
{
    Properties
    {
        [Toggle] _Liquid ("Blood spray", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Liquid;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, half4 color : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.uv = uv;
                output.color = color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // A narrow tail and a chipped leading edge, with no additive glow.
                float2 uv = input.uv;
                float width = min(uv.y * 0.66, (1.0 - uv.y) * 1.8);
                float edge = abs(uv.x - 0.5) - width;
                if (_Liquid > 0.5)
                {
                    // Break up the outline and deepen the center of the spray.
                    float2 p = uv - 0.5;
                    p.x *= 1.25 - 1.2 * p.y;
                    float grain = frac(52.982 * frac(dot(floor(uv * float2(16, 42)), float2(0.0671, 0.00584))));
                    edge = length(p) - 0.38 + (grain - 0.5) * 0.28;
                    input.color.rgb *= 0.72h + 0.42h * grain;
                    input.color.a *= 0.55h + 0.45h * grain;
                }
                float aa = max(0.02, 0.5 * fwidth(edge));
                return half4(input.color.rgb, input.color.a * (1.0 - smoothstep(-aa, aa, edge)));
            }
            ENDHLSL
        }
    }
}
