Shader "ArMeasure/PlaneGrid"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (0.55, 0.82, 1.0, 0.22)
        _GridColor ("Grid Color", Color) = (0.85, 0.95, 1.0, 0.85)
        _GridSize ("Grid Size (m)", Float) = 0.1
        _LineWidth ("Line Width", Range(0.01, 0.25)) = 0.06
        _DotWidth ("Dot Width", Range(0.01, 0.4)) = 0.12
        _EdgeFade ("Edge Fade (m)", Float) = 0.16
        _OverlayAlpha ("Overlay Alpha", Range(0, 1)) = 1
        _HasEdgeFade ("Has Edge Fade", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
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
                float4 _BaseColor;
                float4 _GridColor;
                float _GridSize;
                float _LineWidth;
                float _DotWidth;
                float _EdgeFade;
                float _OverlayAlpha;
                float _HasEdgeFade;
            CBUFFER_END

            // Allow a global fade so all planes can dim together after a point is placed.
            float _PlaneOverlayAlpha;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 fadeUV : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 planePos : TEXCOORD0;
                float edgeDist : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.planePos = input.positionOS.xz;
                output.edgeDist = input.fadeUV.x;
                return output;
            }

            float gridLine(float2 pos, float size, float width)
            {
                float2 g = abs(frac(pos / size) - 0.5);
                float2 w = fwidth(pos / size) * 1.5;
                float2 line2 = 1.0 - smoothstep(width - w, width + w, g * 2.0);
                return max(line2.x, line2.y);
            }

            float gridDots(float2 pos, float size, float width)
            {
                float2 g = frac(pos / size) - 0.5;
                float r = length(g);
                float fw = fwidth(r) * 1.5;
                return 1.0 - smoothstep(width - fw, width + fw, r);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float size = max(_GridSize, 0.01);
                float lines = gridLine(input.planePos, size, _LineWidth);
                float dots = gridDots(input.planePos, size, _DotWidth);
                float pattern = saturate(lines * 0.55 + dots);

                float edge = _HasEdgeFade > 0.5 ? smoothstep(0.0, 1.0, input.edgeDist) : 1.0;
                float overlay = saturate(_OverlayAlpha * max(_PlaneOverlayAlpha, 0.0001));

                half4 color = lerp(_BaseColor, _GridColor, pattern);
                color.a *= edge * overlay;
                return color;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
