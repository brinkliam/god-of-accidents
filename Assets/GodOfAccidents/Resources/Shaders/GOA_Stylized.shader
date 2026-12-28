// God of Accidents — stylized miniature-diorama lighting.
// Vertex colours carry albedo (rgb) and wind-sway weight (a). Wrapped lambert + hemisphere ambient + rim light,
// real-time main-light shadows, additional point lights (fires, lanterns), season tint and snow.
Shader "GOA/Stylized"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,0)
        _Wind ("Wind Sway", Range(0,2)) = 0
        _Foliage ("Foliage (season tint)", Range(0,1)) = 0
        _SnowAmount ("Snow Receptivity", Range(0,1)) = 1
        _Wrap ("Light Wrap", Range(0,1)) = 0.45
        _Rim ("Rim Strength", Range(0,1)) = 0.25
        _Gloss ("Gloss", Range(0,1)) = 0.05
        _NightGlow ("Night-only emission", Range(0,1)) = 0
        _UVMask ("Use UV.x as season/snow mask", Range(0,1)) = 0
        _Detail ("Surface detail (0 none, 1 building, 2 leaves, 3 ground, 4 rock)", Float) = 0
        _Frost ("Blades that shrink and whiten under snow", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Wind;
            half _Foliage;
            half _SnowAmount;
            half _Wrap;
            half _Rim;
            half _Gloss;
            half _NightGlow;
            half _UVMask;
            half _Detail;
            half _Frost;
        CBUFFER_END
        #include "GOA_Village.hlsl"

        float4 _GOA_WindDir;      // xz direction, w = strength
        half4 _GOA_SeasonTint;    // rgb tint, a = amount
        half _GOA_Snow;
        half _GOA_Night;
        half4 _GOA_AmbientSky;
        half4 _GOA_AmbientGround;
        half4 _GOA_RimColor;
        // greyscale detail; 0.5 = no change. From CC0 photo scans (Poly Haven): R = grass, G = dry earth.
        // B = blades of grass seen from above, painted by tools/art/grass_blades.py
        TEXTURE2D(_GOA_GroundDetail); SAMPLER(sampler_GOA_GroundDetail);
        half _GOA_GroundDetailOn;

        // ---- procedural surface detail (no textures needed): world-space patterns, faded with distance
        float GoaHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float GoaNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = GoaHash(i), b = GoaHash(i + float2(1, 0)), c = GoaHash(i + float2(0, 1)), d = GoaHash(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // how white this spot is: even in the depth of winter, in patches while the snow comes and goes
        // poke: more than 0 where something looks out of the first snow, less than 0 where it settles first
        half GoaSnow(float3 p, half poke)
        {
            if (_GOA_Snow < 0.01) return 0;
            half m = GoaNoise(p.xz * 0.21) * 0.62 + GoaNoise(p.xz * 0.93) * 0.38;
            return max(_GOA_Snow, 0.7) * smoothstep(0.0, 0.3, _GOA_Snow * 1.86 - m - poke);
        }

        half GoaDetail(half mode, float3 p, half3 n, half3 albedo, float dist)
        {
            half shade = 1.0;
            half nearK = saturate(1.0 - (dist - 35.0) / 160.0);   // fine patterns fade out before they can shimmer
            if (mode < 0.5) return 1.0;
            if (mode < 1.5)
            {
                // buildings
                float2 t = normalize(float2(-n.z, n.x) + 1e-4);
                float u = dot(p.xz, t);
                if (abs(n.y) < 0.35)
                {
                    half sat = max(albedo.r, max(albedo.g, albedo.b)) - min(albedo.r, min(albedo.g, albedo.b));
                    if (albedo.r > albedo.g * 1.3 && albedo.r > 0.25)
                    {
                        // brick: small courses, offset every other row
                        float row = p.y * 5.6; float rr = floor(row);
                        float cu = u * 2.6 + rr * 0.5;
                        half mortar = (frac(row) < 0.12 || frac(cu) < 0.06) ? 0.72 : 1.0;
                        shade = mortar * (0.88 + 0.2 * GoaHash(float2(floor(cu), rr)));
                    }
                    else if (sat < 0.07)
                    {
                        // stone: running-bond blocks
                        float row = p.y * 2.3; float rr = floor(row);
                        float cu = u * 1.25 + rr * 0.5;
                        half mortar = (frac(row) < 0.08 || frac(cu) < 0.05) ? 0.76 : 1.0;
                        shade = mortar * (0.9 + 0.18 * GoaHash(float2(floor(cu), rr)));
                    }
                    else
                    {
                        // lap siding: a shadow line under each board, staggered butt joints, a little grain
                        float row = p.y * 3.6; float rr = floor(row);
                        shade = lerp(0.76, 1.04, smoothstep(0.0, 0.28, frac(row)));
                        if (frac(u * 0.42 + rr * 0.37) < 0.014) shade *= 0.84;
                        shade *= 1.0 + (GoaNoise(float2(u * 5.0, row * 0.6)) - 0.5) * 0.09;
                    }
                }
                else if (n.y < 0.97)
                {
                    // shingles: staggered courses down the slope, each tile slightly different
                    float row = p.y * 4.4; float rr = floor(row);
                    float cu = u * 2.4 + rr * 0.5;
                    shade = lerp(0.7, 1.05, smoothstep(0.0, 0.38, frac(row)));
                    if (frac(cu) < 0.07) shade *= 0.82;
                    shade *= 0.86 + 0.24 * GoaHash(float2(floor(cu), rr));
                }
                return lerp(1.0, shade, nearK);
            }
            if (mode < 2.5)
            {
                // leaves: soft clumps, a few bright leaves, darker undersides
                float2 q = float2(p.x + p.y * 0.7, p.z - p.y * 0.55);
                half clumps = smoothstep(0.3, 0.78, GoaNoise(q * 1.5));
                shade = lerp(0.8, 1.13, clumps) * lerp(0.86, 1.0, saturate(n.y * 0.5 + 0.5));
                half speck = GoaHash(floor(q * 9.0));
                shade *= lerp(1.0, speck > 0.92 ? 1.16 : (speck < 0.06 ? 0.86 : 1.0), nearK);
                return shade;
            }
            if (mode < 3.5)
            {
                // ground: broad patches, mid tufts, blade streaks and speckle
                half g1 = GoaNoise(p.xz * 0.33);
                half g2 = GoaNoise(p.xz * 1.9);
                half streak = GoaNoise(float2(p.x * 6.5 + p.z * 2.1, p.z * 0.9 - p.x * 0.4));
                shade = 0.88 + 0.14 * g1 + 0.08 * g2;
                shade += (streak - 0.5) * 0.12 * nearK;
                half sp = GoaHash(floor(p.xz * 5.5));
                shade *= lerp(1.0, sp > 0.9 ? 1.08 : (sp < 0.08 ? 0.92 : 1.0), nearK);
                if (_GOA_GroundDetailOn > 0.5)
                {
                    // two scales, rotated against each other, so the 4 m scan never shows a repeat
                    half2 d1 = SAMPLE_TEXTURE2D(_GOA_GroundDetail, sampler_GOA_GroundDetail, p.xz * 0.25).rg;
                    half2 d2 = SAMPLE_TEXTURE2D(_GOA_GroundDetail, sampler_GOA_GroundDetail, float2(p.x * 0.61 - p.z * 0.35, p.x * 0.35 + p.z * 0.61) * 0.16).rg;
                    half2 d = d1 * 0.6 + d2 * 0.4;
                    half grassy = saturate((albedo.g - albedo.r) * 7.0);   // green ground reads as grass, brown as soil and paths
                    half v = lerp(d.g, d.r, grassy) - 0.5;
                    shade *= 1.0 + v * lerp(0.75, 0.6, grassy) * lerp(0.35, 1.0, nearK);
                }
                return shade;
            }
            // rock and bark: mottled
            return 0.86 + 0.22 * GoaNoise(p.xz * 1.7 + p.y * 1.3);
        }

        // Everything about the ground that is drawn finer than its corners: the frayed edges of lanes, the paving round the
        // well, the furrows of the fields, and the shade at the foot of the houses. Snow lies where nobody treads.
        // field: across the furrows (one per row of crops), metres to the field's edge (inside is more than 0), how far across
        // grassy: how much of a meadow it is, whatever the season has made of its colour
        half3 GoaGround(half3 albedo, float3 p, float3 field, float dist, half grassy, inout half snowy, out half poke)
        {
            half nearK = saturate(1.0 - (dist - 35.0) / 160.0);
            float2 uv = GoaVillageUV(p);
            half cover = GoaVillageCover(uv);
            half4 vil = SAMPLE_TEXTURE2D(_GOA_Village, sampler_GOA_Village, uv) * cover;
            half n1 = GoaNoise(p.xz * 1.3), n2 = GoaNoise(p.xz * 4.7);
            half fray = n1 * 0.6 + n2 * 0.3;                                          // 0..0.9

            // The meadow is painted blade by blade: light tips over dark roots. Small ones for somebody who looks closely and
            // large ones for the view from above, turned against each other. Whatever ends in the grass ends between its blades.
            half over = 0;
            if (_GOA_GroundDetailOn > 0.5)
            {
                half small = SAMPLE_TEXTURE2D(_GOA_GroundDetail, sampler_GOA_GroundDetail, p.xz * 0.25).b - 0.5;
                half large = SAMPLE_TEXTURE2D(_GOA_GroundDetail, sampler_GOA_GroundDetail, float2(p.x * 0.8 - p.z * 0.6, p.x * 0.6 + p.z * 0.8) * 0.1).b - 0.5;
                half b = (small * 0.6 + large * 0.85) * nearK;
                albedo *= 1.0 + b * grassy * half3(1.25, 1.05, 0.5);
                over = b;
            }
            poke = over * grassy;

            half ploughed = smoothstep(0.0, 0.35, field.y + fray * 0.5 - 0.3 - over * 0.9);
            float w = fwidth(field.x);                                                // (measured out here: not allowed inside a branch)
            if (ploughed > 0.002)
            {
                // ridge and furrow, fading to an even brown before the lines get too thin to draw
                half ridge = lerp(0.5 + 0.5 * cos(field.x * 6.2831853), 0.5, saturate(w * 2.4 - 0.45));
                half turned = smoothstep(-0.02, 0.02, _GOA_Ploughed - field.z + (n1 - 0.5) * 0.02);
                half3 soil = _GOA_Soil.rgb * lerp(0.86, 1.16, n2) * lerp(0.62, 1.28, ridge);
                soil = lerp(lerp(soil, _GOA_Earth.rgb * lerp(0.8, 1.1, n1), 0.45), soil, turned);   // last year's stubble is paler
                albedo = lerp(albedo, soil, ploughed);
                // on turned earth the snow lies in the furrows and the ridges are bare
                half lies = lerp(0.9, smoothstep(0.8, 0.25, ridge + (n2 - 0.5) * 0.5) * 0.85, turned);
                snowy = lerp(snowy, lies, ploughed);
                poke *= 1.0 - ploughed;
            }

            float d = 4.0 - 4.0 * vil.b;                                              // metres to the middle of the lane
            half lane = smoothstep(1.45, 1.05, d + fray * 0.8 - 0.35 + over * 1.5) * cover;
            if (lane > 0.002)
            {
                half3 earth = lerp(_GOA_EarthDark.rgb, _GOA_Earth.rgb, saturate(n1 * 0.9 + n2 * 0.35 - 0.1));
                float rut = (d - 0.55) * 5.5;
                earth *= 1.0 - 0.2 * exp(-rut * rut) * nearK;                         // two ruts where the carts go
                half pebble = GoaHash(floor(p.xz * 7.0));
                earth *= lerp(1.0, pebble > 0.95 ? 1.32 : 1.0, nearK * 0.8);
                albedo = lerp(albedo, earth, lane);
                snowy = lerp(snowy, 0.3 + 0.35 * n1, lane);
                poke *= 1.0 - lane;
            }

            float r = length(p.xz);
            half paved = smoothstep(7.2, 6.8, r + fray * 1.1 - 0.4 + over * 1.5);
            if (paved > 0.002)
            {
                // stones set in rings round the well
                const float Course = 0.44;
                float ring = floor(r / Course), count = max(6.0, floor(ring * 5.4 + 3.0));
                float s = (atan2(p.z, p.x) / 6.2831853 + 0.5) * count + ring * 0.37;
                float stone = floor(s); stone -= count * floor(stone / count);
                float2 f = float2(frac(s), frac(r / Course));
                f = min(f, 1.0 - f) * float2(max(r, 0.5) * 6.2831853 / count, Course);   // metres to the joint
                half joint = smoothstep(0.012, 0.05, min(f.x, f.y));
                half h = GoaHash(float2(stone, ring));
                half3 rock = _GOA_Paving.rgb * lerp(0.74, 1.18, h) * lerp(half3(1.04, 1.0, 0.94), half3(0.95, 1.0, 1.06), frac(h * 7.0));
                rock *= lerp(1.0, lerp(0.52, 1.0, joint), saturate(nearK * 1.2 - 0.1));
                albedo = lerp(albedo, rock, paved);
                snowy = lerp(snowy, 0.32 + 0.3 * n1 + 0.25 * (1.0 - joint) * nearK, paved);
                poke *= 1.0 - paved;
            }
            // nothing stands on the ground without darkening it a little
            albedo *= 1.0 - 0.46 * vil.g;
            snowy *= 1.0 - 0.35 * vil.g;
            return albedo;
        }

        // grass bows under snow until only the tips look out
        float3 GoaBlade(float3 positionOS) { positionOS.y *= 1.0 - 0.6 * _GOA_Snow * _Frost; return positionOS; }

        float3 ApplyWind(float3 positionWS, half weight)
        {
            if (_Wind <= 0.001 || weight <= 0.001) return positionWS;
            float phase = positionWS.x * 0.37 + positionWS.z * 0.29;
            float strength = 0.25 + _GOA_WindDir.w;
            float sway = sin(_Time.y * (1.3 + _GOA_WindDir.w) + phase) * 0.6 + sin(_Time.y * 3.1 + phase * 2.3) * 0.25;
            float2 dir = _GOA_WindDir.xz;
            positionWS.xz += dir * (sway + strength * 0.6) * _Wind * weight * 0.18;
            positionWS.y -= abs(sway) * _Wind * weight * 0.03;
            return positionWS;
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fog : TEXCOORD2;
                half variation : TEXCOORD3;
                half mask : TEXCOORD4;
                float3 field : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(GoaBlade(v.positionOS.xyz));
                ws = ApplyWind(ws, v.color.a);
                o.positionWS = ws;
                o.field = v.uv.yzw;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.mask = lerp(1.0, v.uv.x, _UVMask);
                o.fog = ComputeFogFactor(o.positionCS.z);
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                o.variation = frac(sin(dot(origin.xz, float2(12.9898, 78.233))) * 43758.5453);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.normalWS);
                half3 albedo = i.color.rgb * _BaseColor.rgb;

                // per-object variation for foliage and season tint
                if (_Foliage > 0.001)
                {
                    albedo *= lerp(1.0, lerp(0.86, 1.12, i.variation), 1 - _UVMask);
                    albedo = lerp(albedo, albedo * _GOA_SeasonTint.rgb * 1.6, _GOA_SeasonTint.a * _Foliage * i.mask);
                }
                float dist = length(_WorldSpaceCameraPos - i.positionWS);
                half snowy = lerp(1.0, saturate(i.mask + 0.35), _UVMask);
                half poke = 0;
                if (_Detail > 2.5 && _Detail < 3.5) albedo = GoaGround(albedo, i.positionWS, i.field, dist, saturate((i.color.g - i.color.r) * 7.0), snowy, poke);
                albedo *= GoaDetail(_Detail, i.positionWS, n, albedo, dist);
                half white = GoaSnow(i.positionWS, poke);
                half snow = saturate((n.y - 0.45) * 2.5) * white * _SnowAmount * snowy;
                snow = max(snow, _Frost * white * saturate(0.25 + i.color.a));   // blades stand upright: they whiten from the tip
                albedo = lerp(albedo, half3(0.93, 0.95, 1.0), snow);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = dot(n, mainLight.direction);
                half wrapped = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half3 lit = albedo * mainLight.color * wrapped * lerp(0.35, 1.0, shadow);

                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                if (_Gloss > 0.001)
                {
                    half3 h = normalize(mainLight.direction + viewDir);
                    lit += mainLight.color * pow(saturate(dot(n, h)), 8 + _Gloss * 120) * _Gloss * shadow;
                }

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

                half fres = pow(1.0 - saturate(dot(n, viewDir)), 3);
                half3 rim = _GOA_RimColor.rgb * fres * _Rim * (0.4 + wrapped);

                extra += albedo * GoaLamplight(i.positionWS) * (0.55 + 0.45 * saturate(n.y + 0.35));
                half3 emission = _EmissionColor.rgb * lerp(1.0, _GOA_Night, _NightGlow);
                half3 col = lit + ambient + extra + rim + emission;
                col = MixFog(col, i.fog);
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

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; };

            V vertShadow(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = ApplyWind(TransformObjectToWorld(GoaBlade(v.positionOS.xyz)), v.color.a);
                float3 nws = TransformObjectToWorldNormal(v.normalOS);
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
            struct A { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; };
            V vertDepth(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(GoaBlade(v.positionOS.xyz)), v.color.a));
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
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };
            V vertDN(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(GoaBlade(v.positionOS.xyz)), v.color.a));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 fragDN(V i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
