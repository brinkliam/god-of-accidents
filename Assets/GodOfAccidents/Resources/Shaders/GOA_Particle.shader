// God of Accidents — soft particle (smoke, fire, embers, rain, fireflies, dust, magic).
// Shapes 0-2 are drawn from maths; shape 3 is a painted smoke puff from a 4x2 atlas (Kenney, CC0).
Shader "GOA/Particle"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1,1,1,1)
        _Softness ("Softness", Range(0.01, 1)) = 0.6
        _Shape ("Shape 0 disc 1 streak 2 puff 3 painted puff", Range(0,3)) = 0
        _MainTex ("Puff atlas (4x2)", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 10
        _FogAmount ("Fog", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half _Softness; half _Shape; half _SrcBlend; half _DstBlend; half _FogAmount;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct A { float4 positionOS : POSITION; float3 uv : TEXCOORD0; half4 color : COLOR; };   // uv.z = stable random per particle
            struct V { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; };

            V vert(A v)
            {
                V o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float2 p = i.uv.xy * 2 - 1;
                float r;
                if (_Shape > 2.5)
                {
                    // painted puff: one of eight cells, chosen by the particle's own random number
                    float cell = floor(saturate(i.uv.z) * 7.999);
                    float2 uv = (i.uv.xy + float2(fmod(cell, 4), 1 - floor(cell / 4))) * float2(0.25, 0.5);
                    half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                    half4 pc = i.color * _Color;
                    pc.rgb *= lerp(0.72, 1.08, t.r); // the painting's own light and shadow
                    pc.a *= t.a;
                    half3 prgb = lerp(pc.rgb, MixFog(pc.rgb, i.fog), _FogAmount);
                    if (_DstBlend < 1.5) prgb *= pc.a;
                    return half4(prgb, pc.a);
                }
                if (_Shape > 1.5)
                {
                    float wob = sin(atan2(p.y, p.x) * 5 + i.color.a * 8) * 0.08;
                    r = length(p) + wob;
                }
                else if (_Shape > 0.5) r = length(float2(p.x * 2.5, p.y));
                else r = length(p);
                half a = saturate((1 - r) / max(0.01, _Softness));
                half4 c = i.color * _Color;
                c.a *= a;
                half3 rgb = c.rgb;
                rgb = lerp(rgb, MixFog(rgb, i.fog), _FogAmount);
                // additive blends want premultiplied colour
                if (_DstBlend < 1.5) rgb *= c.a;
                return half4(rgb, c.a);
            }
            ENDHLSL
        }
    }
}
