// God of Accidents — animals and loose things. One body drawn for many at once: every corner knows which leg, head or tail
// it belongs to and where that limb turns, so a stride is a little arithmetic instead of a skeleton.
// Lighting matches GOA/Stylized, so they stand in the same light as the village.
Shader "GOA/Beast"
{
    Properties
    {
        _Wrap ("Light Wrap", Range(0,1)) = 0.42
        _Rim ("Rim Strength", Range(0,1)) = 0.55
        _Gloss ("Gloss", Range(0,1)) = 0.06
        _Depth ("Colour depth (1 pastel, 2.2 full)", Range(1,2.2)) = 1.45
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half _Wrap;
            half _Rim;
            half _Gloss;
            half _Depth;
        CBUFFER_END

        half4 _GOA_AmbientSky;
        half4 _GOA_AmbientGround;
        half4 _GOA_RimColor;
        #include "GOA_Village.hlsl"

        UNITY_INSTANCING_BUFFER_START(Person)
            UNITY_DEFINE_INSTANCED_PROP(float4, _A)   // where in the stride, how long the stride, head down, tail
            UNITY_DEFINE_INSTANCED_PROP(float4, _B)   // tint, flash
        UNITY_INSTANCING_BUFFER_END(Person)

        struct Body
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;          // a = how much of the tint applies
            float4 limb : TEXCOORD0;      // which part (0 body, 1-4 legs, 5 head, 6 tail, 7-8 wings), then where it turns (y, z) and how far
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        void Turn(inout float3 p, inout float3 n, float2 pivot, float angle)   // about the side-to-side axis
        {
            float s, c; sincos(angle, s, c);
            float2 q = p.yz - pivot;
            p.yz = pivot + float2(q.x * c - q.y * s, q.x * s + q.y * c);
            n.yz = float2(n.y * c - n.z * s, n.y * s + n.z * c);
        }

        void Move(Body v, out float3 positionOS, out float3 normalOS)
        {
            float4 a = UNITY_ACCESS_INSTANCED_PROP(Person, _A);
            float3 p = v.positionOS.xyz, n = v.normalOS;
            float part = v.limb.x;
            float aloft = step(1.5, a.y);     // on the wing: no stride, and the beat is the wings'
            a.y *= 1.0 - aloft;
            float fast = saturate(a.y * 1.6 - 0.75);
            if (part > 0.5 && part < 4.5)
            {
                // a walk moves the diagonal legs together; a gallop throws the front pair, then the back pair
                float walk = (part < 1.5 || part > 3.5) ? 0.0 : 3.14159;
                float run = part < 2.5 ? 0.35 * part : 3.0 + 0.35 * part;
                float k = a.x + lerp(walk, run, fast);
                float below = saturate((v.limb.y - p.y) / max(v.limb.y, 0.01));
                Turn(p, n, v.limb.yz, sin(k) * a.y * 0.75 * v.limb.w);
                p.y += max(0.0, cos(k)) * a.y * 0.22 * v.limb.y * below;
            }
            else if (part > 4.5 && part < 5.5)
                Turn(p, n, v.limb.yz, (a.z * 1.25 + sin(a.x * 2.0) * a.y * 0.07) * v.limb.w);
            else if (part > 6.5)
            {
                // wings: spread and beating in the air, tucked in on the ground (for them the last number is where they join the body)
                float side = part < 7.5 ? -1.0 : 1.0, span = max(0.0, p.x * side - v.limb.w);
                float s, c; sincos(cos(a.w) * 0.95 + 0.15, s, c);
                p.x = side * (v.limb.w + span * lerp(0.08, c, aloft));
                p.y += span * lerp(-0.22, s, aloft);
                p.z -= span * 0.35 * (1.0 - aloft);
            }
            else if (part > 5.5)
            {
                float s, c; sincos(sin(a.w) * 0.6 * v.limb.w, s, c);
                float2 q = float2(p.x, p.z - v.limb.z);
                p.x = q.x * c - q.y * s; p.z = v.limb.z + q.x * s + q.y * c;
            }
            Turn(p, n, float2(0.35, 0.0), sin(a.x + 0.6) * 0.16 * fast * a.y);
            p.y += abs(sin(a.x)) * a.y * (0.03 + 0.12 * fast);
            positionOS = p; normalOS = n;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half3 fogFlashLow : TEXCOORD2;
            };

            Varyings vert(Body v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                Move(v, p, n);
                float3 ws = TransformObjectToWorld(p);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(n);

                float4 b = UNITY_ACCESS_INSTANCED_PROP(Person, _B);
                o.color.rgb = pow(max(v.color.rgb * lerp(float3(1, 1, 1), b.rgb, v.color.a), 0.0), _Depth);
                o.color.a = 0;
                // hooves and bellies a little darker, so they stand on the ground instead of floating over it
                o.fogFlashLow = half3(ComputeFogFactor(o.positionCS.z), b.w, lerp(0.74, 1.0, saturate(p.y * 2.2 + 0.1)));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 albedo = i.color.rgb * i.fogFlashLow.z;

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = dot(n, mainLight.direction);
                half wrapped = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 lit = albedo * mainLight.color * wrapped * lerp(0.35, 1.0, shadow);

                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 h = normalize(mainLight.direction + viewDir);
                lit += mainLight.color * pow(saturate(dot(n, h)), 8 + _Gloss * 120) * _Gloss * shadow;

                half3 ambient = lerp(_GOA_AmbientGround.rgb, _GOA_AmbientSky.rgb, n.y * 0.5 + 0.5) * albedo;

                half3 extra = 0;
                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                    half ldot = saturate((dot(n, l.direction) + 0.6) / 1.6);
                    extra += albedo * l.color * l.distanceAttenuation * ldot;
                LIGHT_LOOP_END
                #endif

                extra += albedo * GoaLamplight(i.positionWS);

                half fres = pow(1.0 - saturate(dot(n, viewDir)), 3);
                half3 rim = _GOA_RimColor.rgb * fres * _Rim * (0.4 + wrapped);

                half3 col = lit + ambient + extra + rim;
                col += half3(1.0, 0.82, 0.45) * i.fogFlashLow.y * (0.25 + fres);   // a flash of gold when fate touches it
                col = MixFog(col, i.fogFlashLow.x);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;
            struct V { float4 positionCS : SV_POSITION; };

            V vertShadow(Body v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                Move(v, p, n);
                float3 ws = TransformObjectToWorld(p);
                float3 nws = TransformObjectToWorldNormal(n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - ws);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nws, ld));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }
            half4 fragShadow(V i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            struct V { float4 positionCS : SV_POSITION; };
            V vertDepth(Body v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                Move(v, p, n);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(p));
                return o;
            }
            half4 fragDepth(V i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            struct V { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };
            V vertDN(Body v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                Move(v, p, n);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(p));
                o.normalWS = TransformObjectToWorldNormal(n);
                return o;
            }
            half4 fragDN(V i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
