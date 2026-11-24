Shader "ArMeasure/MeasureLine"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.9, 0.28, 1)
        _Dash ("Dash Period (m, 0=solid)", Float) = 0
        _DashFill ("Dash Fill", Range(0.2, 0.95)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
        }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Dash;
                float _DashFill;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                if (_Dash > 0.0001)
                {
                    float g = frac(input.uv.x / _Dash);
                    float fw = max(fwidth(g), 0.01);
                    float dash = 1.0 - smoothstep(_DashFill, _DashFill + fw, g);
                    if (dash < 0.01)
                        discard;
                    half4 dashed = _Color;
                    dashed.a *= dash;
                    return dashed;
                }
                return _Color;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
