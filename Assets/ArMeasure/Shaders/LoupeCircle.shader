Shader "ArMeasure/LoupeCircle"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _BorderColor ("Border Color", Color) = (1, 1, 1, 0.96)
        _OuterRimColor ("Outer Rim Color", Color) = (0.04, 0.06, 0.09, 0.72)
        _CrossColor ("Crosshair Color", Color) = (1.0, 0.85, 0.2, 0.95)
        _CenterOffset ("Center Offset", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "LoupeCircle"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _BorderColor;
                float4 _OuterRimColor;
                float4 _CrossColor;
                float4 _CenterOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = (half4)(input.color * _Color);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                float fw = max(fwidth(r), 0.004);

                // Circular mask with smooth anti-aliased edge
                float circleAlpha = 1.0 - smoothstep(1.0 - fw * 1.5, 1.0, r);
                if (circleAlpha <= 0.001)
                    return half4(0, 0, 0, 0);

                half4 texCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half3 rgb = texCol.rgb;

                // Subtle dark outer rim (0.94..1.0) and crisp white border ring (0.87..0.95)
                float rimMask = smoothstep(0.935 - fw, 0.935 + fw, r);
                float borderMask = smoothstep(0.865 - fw, 0.865 + fw, r) * (1.0 - smoothstep(0.945 - fw, 0.945 + fw, r));
                rgb = lerp(rgb, (half3)_OuterRimColor.rgb, (half)(rimMask * _OuterRimColor.a));
                rgb = lerp(rgb, (half3)_BorderColor.rgb, (half)(borderMask * _BorderColor.a));

                // Center crosshair + small dot (shifted if crop was clamped near screen edge)
                float2 cp = p - _CenterOffset.xy * 2.0;
                float cr = length(cp);
                float inside = 1.0 - smoothstep(0.85 - fw, 0.85 + fw, r);
                float aa = max(fwidth(cp.x), 0.004);
                float lineHalfW = 0.014;
                float armOuter = 0.24;
                float armInner = 0.055;

                float hBar = (1.0 - smoothstep(lineHalfW, lineHalfW + aa, abs(cp.y)))
                           * smoothstep(armInner - aa, armInner + aa, abs(cp.x))
                           * (1.0 - smoothstep(armOuter - aa, armOuter + aa, abs(cp.x)));
                float vBar = (1.0 - smoothstep(lineHalfW, lineHalfW + aa, abs(cp.x)))
                           * smoothstep(armInner - aa, armInner + aa, abs(cp.y))
                           * (1.0 - smoothstep(armOuter - aa, armOuter + aa, abs(cp.y)));
                float dotMask = 1.0 - smoothstep(0.028 - aa, 0.028 + aa, cr);
                float crossMask = saturate(max(max(hBar, vBar), dotMask)) * inside;

                // Subtle dark halo behind crosshair for contrast on bright floors/walls
                float haloW = lineHalfW + 0.014;
                float hHalo = (1.0 - smoothstep(haloW, haloW + aa, abs(cp.y)))
                            * smoothstep(armInner - 0.015 - aa, armInner - 0.015 + aa, abs(cp.x))
                            * (1.0 - smoothstep(armOuter + 0.015 - aa, armOuter + 0.015 + aa, abs(cp.x)));
                float vHalo = (1.0 - smoothstep(haloW, haloW + aa, abs(cp.x)))
                            * smoothstep(armInner - 0.015 - aa, armInner - 0.015 + aa, abs(cp.y))
                            * (1.0 - smoothstep(armOuter + 0.015 - aa, armOuter + 0.015 + aa, abs(cp.y)));
                float dotHalo = 1.0 - smoothstep(0.044 - aa, 0.044 + aa, cr);
                float haloMask = saturate(max(max(hHalo, vHalo), dotHalo)) * inside;

                rgb = lerp(rgb, half3(0.02, 0.03, 0.05), (half)(haloMask * 0.55));
                rgb = lerp(rgb, (half3)_CrossColor.rgb, (half)(crossMask * _CrossColor.a));

                half alpha = (half)(circleAlpha * input.color.a);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
