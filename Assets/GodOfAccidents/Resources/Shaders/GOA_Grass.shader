// God of Accidents - the meadow. One patch of tufts is drawn again and again (see Grass.cs); where each blade stands, how
// tall it grows, what colour it has and whether it grows there at all is looked up here: in the ground's own colour and
// height, and in the village seen from above. It thins out with distance, a tuft at a time, so that nobody sees it happen.
Shader "GOA/Grass"
{
    Properties
    {
        _Near ("Full density up to (m)", Float) = 38
        _Far ("Gone from (m)", Float) = 175
        _Share ("Share of the tufts in the mesh", Range(0,1)) = 1
        _Wrap ("Light wrap (as on the ground)", Range(0,1)) = 0.3
        _Tall ("Height", Float) = 1
        _Tip ("How much lighter the tips are", Float) = 1.34
        _Root ("How much darker the roots are", Float) = 0.84
        _Back ("Light through the blades", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Grass"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Near, _Far, _Share, _Tall;
                half _Wrap, _Tip, _Root, _Back;
            CBUFFER_END
            #include "GOA_Village.hlsl"

            TEXTURE2D(_GOA_GroundTint); SAMPLER(sampler_GOA_GroundTint);   // rgb = the ground's colour, a = how much of it is grass
            TEXTURE2D(_GOA_GroundHigh); SAMPLER(sampler_GOA_GroundHigh);
            float4 _GOA_GroundArea;                                        // the corner (x, z), 1 / the size, half a texel
            float4 _GOA_WindDir;
            half4 _GOA_SeasonTint, _GOA_AmbientSky, _GOA_AmbientGround;
            half _GOA_Snow;

            struct A
            {
                float4 positionOS : POSITION;   // x, z: where the tuft stands in the patch; y: how high up the blade
                float4 uv : TEXCOORD0;          // xy: this corner from the middle of the tuft; z: its turn to go; w: chance
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct V
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 albedo : COLOR;           // a = fog
                half3 light : TEXCOORD1;        // everything but the sun
                half3 sun : TEXCOORD2;
            };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            V vert(A v)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 root = TransformObjectToWorld(float3(v.positionOS.x, 0, v.positionOS.z));
                float2 off = mul((float3x3)UNITY_MATRIX_M, float3(v.uv.x, 0, v.uv.y)).xz;
                float turn = v.uv.z, chance = v.uv.w, tip = step(0.01, v.positionOS.y);

                float2 g = (root.xz - _GOA_GroundArea.xy) * _GOA_GroundArea.z + _GOA_GroundArea.w;
                half4 ground = SAMPLE_TEXTURE2D_LOD(_GOA_GroundTint, sampler_GOA_GroundTint, g, 0);
                root.y = SAMPLE_TEXTURE2D_LOD(_GOA_GroundHigh, sampler_GOA_GroundHigh, g, 0).r;
                float2 vu = GoaVillageUV(root);
                half4 vil = SAMPLE_TEXTURE2D_LOD(_GOA_Village, sampler_GOA_Village, vu, 0) * GoaVillageCover(vu);
                float lane = 4.0 - 4.0 * vil.b;                             // metres to the middle of the nearest lane

                float dist = distance(_WorldSpaceCameraPos, root);
                float keep = min(1.0, _Near * _Near / max(1.0, dist * dist)) * saturate((_Far - dist) * 0.04);
                float left = keep * _Share * (1.0 - 0.65 * saturate(_GOA_Snow * 1.3));
                float grow = smoothstep(0.42, 0.8, ground.a) * smoothstep(1.15, 1.95, lane - chance * 0.5) * (1.0 - smoothstep(0.35, 0.6, vil.a))
                           * smoothstep(0.0, 0.16, (left - turn) / max(0.02, left));
                if (grow < 0.08) { o.positionCS = float4(2, 2, 2, 1); return o; }   // nothing grows here

                float lush = Noise(root.xz * 0.13);
                float tall = _Tall * lerp(0.6, 1.4, lush) * lerp(0.62, 1.0, saturate((lane - 1.6) * 0.45)) * (1.0 + 0.4 * vil.g) * grow * (1.0 - 0.5 * _GOA_Snow);
                float wide = min(2.3, rsqrt(max(keep, 0.04)));              // fewer of them, but broader: the meadow stays as full
                float h = v.positionOS.y * tall * lerp(1.0, wide, 0.35);

                // the wind goes over the meadow in long waves
                float2 dir = _GOA_WindDir.xz;
                float blow = _GOA_WindDir.w;
                float wave = Noise(root.xz * 0.085 - dir * (_Time.y * (0.45 + 1.5 * blow)));
                float bend = wave * wave * (0.35 + 1.25 * blow) + sin(_Time.y * 3.3 + chance * 6.28 + root.x * 0.7) * 0.05 * (0.5 + blow);
                float3 ws = root + float3(off.x * wide, h - 0.03, off.y * wide);
                ws.xz += dir * (bend * h * 0.75);
                ws.y -= bend * bend * h * 0.22;

                half3 c = ground.rgb * (0.92 + 0.14 * Noise(root.xz * 0.33));
                c = lerp(c, c * _GOA_SeasonTint.rgb * 1.6, _GOA_SeasonTint.a * ground.a);
                c *= lerp(0.88, 1.12, chance);
                c *= tip > 0.5 ? _Tip * (0.93 + 0.2 * wave) : _Root;
                c += half3(0.03, 0.022, 0.0) * tip;
                c *= 1.0 - 0.4 * vil.g * (1.0 - 0.5 * tip);
                c = lerp(c, half3(0.9, 0.93, 1.0), saturate(_GOA_Snow * 1.2) * (0.3 + 0.55 * tip));

                Light sun = GetMainLight();
                half3 view = normalize(_WorldSpaceCameraPos - ws);
                half wrapped = saturate((sun.direction.y + _Wrap) / (1.0 + _Wrap));
                half through = pow(saturate(dot(-view, sun.direction)), 3) * _Back * tip;
                o.sun = sun.color * (wrapped + through);
                o.light = _GOA_AmbientSky.rgb + GoaLamplight(ws);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.albedo = half4(c, ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half shadow = GetMainLight(TransformWorldToShadowCoord(i.positionWS)).shadowAttenuation;
                half3 light = i.light + i.sun * lerp(0.35, 1.0, shadow);
                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                    light += l.color * (l.distanceAttenuation * saturate((l.direction.y + 0.6) / 1.6));
                LIGHT_LOOP_END
                #endif
                return half4(MixFog(i.albedo.rgb * light, i.albedo.a), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
