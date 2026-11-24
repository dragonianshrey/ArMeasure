Shader "ArMeasure/PointDot"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 0.98)
        _Inner ("Inner Radius", Range(0, 0.95)) = 0
        _Outer ("Outer Radius", Range(0.2, 1)) = 0.92
        _Softness ("Softness", Range(0.01, 0.3)) = 0.08
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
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
                float _Inner;
                float _Outer;
                float _Softness;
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
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                float fw = max(fwidth(r), 0.002);
                float outer = 1.0 - smoothstep(_Outer - _Softness - fw, _Outer + fw, r);
                float inner = _Inner > 0.001 ? smoothstep(_Inner - _Softness - fw, _Inner + fw, r) : 1.0;
                float mask = saturate(outer * inner);
                if (mask < 0.01)
                    discard;
                half4 color = _Color;
                color.a *= mask;
                return color;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
