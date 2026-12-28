// God of Accidents — villagers. One body (or hat, tool, load) drawn for many people at once: the pose comes from a texture
// of baked movements, and each person's own numbers say which moment of which movement, how big a head, and what colours.
// Lighting matches GOA/Stylized, so people sit in the same light as the village.
Shader "GOA/Villager"
{
    Properties
    {
        [NoScaleOffset] _Poses ("Baked movements", 2D) = "black" {}
        _HeadMan ("Head joint, first rig", Vector) = (0, 1.586, 0.036, 0)
        _HeadWoman ("Head joint, second rig", Vector) = (0, 1.480, 0.032, 0)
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
            float4 _Poses_TexelSize;
            float4 _HeadMan;
            float4 _HeadWoman;
            half _Wrap;
            half _Rim;
            half _Gloss;
            half _Depth;
        CBUFFER_END
        TEXTURE2D_FLOAT(_Poses); SAMPLER(sampler_Poses);

        half4 _GOA_AmbientSky;
        half4 _GOA_AmbientGround;
        half4 _GOA_RimColor;
        #include "GOA_Village.hlsl"

        UNITY_INSTANCING_BUFFER_START(Person)
            UNITY_DEFINE_INSTANCED_PROP(float4, _A)   // row now, row before, how much of the one before, first column of the rig
            UNITY_DEFINE_INSTANCED_PROP(float4, _B)   // skin, hair, shirt, legs (each colour packed into one number)
            UNITY_DEFINE_INSTANCED_PROP(float4, _C)   // accent, shoes, head size, flash
        UNITY_INSTANCING_BUFFER_END(Person)

        struct Body
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float4 bones : TEXCOORD1;     // 0..1 of 255
            float4 weights : TEXCOORD2;   // three weights, then how much of the head's size applies
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float3x4 Bone(float bone, float column, float row)
        {
            float2 d = _Poses_TexelSize.xy;
            float2 uv = float2((column + bone * 3.0 + 0.5) * d.x, (row + 0.5) * d.y);
            return float3x4(
                SAMPLE_TEXTURE2D_LOD(_Poses, sampler_Poses, uv, 0),
                SAMPLE_TEXTURE2D_LOD(_Poses, sampler_Poses, uv + float2(d.x, 0), 0),
                SAMPLE_TEXTURE2D_LOD(_Poses, sampler_Poses, uv + float2(d.x * 2.0, 0), 0));
        }

        float3x4 Pose(float3 bones, float3 w, float column, float row)
        {
            float3x4 m = Bone(bones.x, column, row) * w.x;
            if (w.y > 0.004) m += Bone(bones.y, column, row) * w.y;
            if (w.z > 0.004) m += Bone(bones.z, column, row) * w.z;
            return m;
        }

        void Move(Body v, out float3 positionOS, out float3 normalOS)
        {
            float4 a = UNITY_ACCESS_INSTANCED_PROP(Person, _A);
            float4 c = UNITY_ACCESS_INSTANCED_PROP(Person, _C);
            float3 bones = floor(v.bones.xyz * 255.0 + 0.5);
            float3x4 m = Pose(bones, v.weights.xyz, a.w, a.x);
            if (a.z > 0.002) m = m * (1.0 - a.z) + Pose(bones, v.weights.xyz, a.w, a.y) * a.z;
            float3 head = a.w < 1.0 ? _HeadMan.xyz : _HeadWoman.xyz;
            float3 p = head + (v.positionOS.xyz - head) * (1.0 + (c.z - 1.0) * v.weights.w);
            positionOS = mul(m, float4(p, 1.0));
            normalOS = mul((float3x3)m, v.normalOS);
        }

        float3 Unpack(float c)
        {
            float r = floor(c / 65536.0);
            float g = floor((c - r * 65536.0) / 256.0);
            return float3(r, g, c - r * 65536.0 - g * 256.0) / 255.0;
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
                half4 color : COLOR;       // a = its own light (lanterns)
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
                float4 c = UNITY_ACCESS_INSTANCED_PROP(Person, _C);
                float region = floor(v.color.a * 10.2 + 0.5);
                float3 dye = float3(1, 1, 1);
                if (region < 0.5) dye = Unpack(b.x);
                else if (region < 1.5) dye = Unpack(b.z);
                else if (region < 2.5) dye = Unpack(b.w);
                else if (region < 3.5) dye = Unpack(c.y);
                else if (region < 4.5) dye = Unpack(b.y);
                else if (region < 5.5) dye = float3(0.12, 0.10, 0.10);
                else if (region < 6.5) dye = float3(0.95, 0.95, 0.92);
                else if (region < 7.5) dye = Unpack(c.x);
                else if (region > 8.5) dye = float3(1.0, 0.8, 0.45);
                o.color.rgb = pow(max(dye * v.color.rgb, 0.0), _Depth);
                o.color.a = region > 8.5 ? 1.0 : 0.0;
                // feet and hems a little darker, so people stand on the ground instead of floating over it
                o.fogFlashLow = half3(ComputeFogFactor(o.positionCS.z), c.w, lerp(0.72, 1.0, saturate(p.y * 1.6 + 0.1)));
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

                half3 col = lit + ambient + extra + rim + i.color.rgb * i.color.a * 1.6;
                col += half3(1.0, 0.82, 0.45) * i.fogFlashLow.y * (0.25 + fres);   // a flash of gold when fate touches them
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
