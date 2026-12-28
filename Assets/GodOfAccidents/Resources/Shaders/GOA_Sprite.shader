// God of Accidents — little flat pictures drawn many at a time: what people feel (hearts, notes, question marks) facing the
// camera, and the soft shadows under feet. Each has its own cell of the atlas, tint and strength.
Shader "GOA/Sprite"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Atlas", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 4
        _Offset ("Pull toward the camera", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+20" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST; float _ZTest; float _Offset;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            UNITY_INSTANCING_BUFFER_START(One)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Cell)   // x, y, width, height in the atlas
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_INSTANCING_BUFFER_END(One)

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 tint : COLOR; };

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += normalize(_WorldSpaceCameraPos - ws) * _Offset;
                o.positionCS = TransformWorldToHClip(ws);
                float4 cell = UNITY_ACCESS_INSTANCED_PROP(One, _Cell);
                o.uv = cell.xy + v.uv * cell.zw;
                o.tint = UNITY_ACCESS_INSTANCED_PROP(One, _Tint);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                return half4(t.rgb * i.tint.rgb, t.a * i.tint.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
