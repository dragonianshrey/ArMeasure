Shader "ArMeasure/ReticleRing"
{
    Properties
    {
        _Color ("Color", Color) = (0.2, 0.9, 1.0, 0.95)
        _DimColor ("Dim Color", Color) = (0.2, 0.9, 1.0, 0.22)
        _Inner ("Inner Radius", Range(0.4, 0.9)) = 0.68
        _Outer ("Outer Radius", Range(0.5, 1.0)) = 0.92
        _CrossWidth ("Cross Width", Range(0.005, 0.08)) = 0.018
        _CrossLength ("Cross Length", Range(0.1, 0.6)) = 0.28
        _Visibility ("Visibility", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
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
                float4 _DimColor;
                float _Inner;
                float _Outer;
                float _CrossWidth;
                float _CrossLength;
                float _Visibility;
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

                float ring = smoothstep(_Inner - fw, _Inner + fw, r) * (1.0 - smoothstep(_Outer - fw, _Outer + fw, r));
                float aa = max(fwidth(p.x), 0.002);
                float cross = (1.0 - smoothstep(_CrossWidth, _CrossWidth + aa, abs(p.x))) *
                              (1.0 - smoothstep(_CrossLength, _CrossLength + aa, abs(p.y)));
                cross = max(cross, (1.0 - smoothstep(_CrossWidth, _CrossWidth + aa, abs(p.y))) *
                                    (1.0 - smoothstep(_CrossLength, _CrossLength + aa, abs(p.x))));
                // Keep the cross inside the ring.
                cross *= 1.0 - smoothstep(_Inner - 0.08, _Inner, r);

                float mask = saturate(ring + cross);
                if (mask < 0.01)
                    discard;

                half4 color = lerp(_DimColor, _Color, saturate(_Visibility));
                color.a *= mask * lerp(0.35, 1.0, saturate(_Visibility));
                return color;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
