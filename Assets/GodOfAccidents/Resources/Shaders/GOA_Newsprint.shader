// God of Accidents — turns a picture of the village into a newspaper photograph: brown ink on cream paper, in rows of dots.
Shader "GOA/Newsprint"
{
    Properties { _MainTex ("Picture", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex; float4 _MainTex_TexelSize;

            float Bright(float3 c) { return dot(c, float3(0.3, 0.59, 0.11)); }

            // whatever the light was like when it was taken, it is printed neither too dark nor too pale
            float Light(float2 uv, float gain)
            {
                float here = Bright(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb), around = Bright(tex2Dlod(_MainTex, float4(uv, 0, 5)).rgb);
                here *= sqrt((here + 0.02) / (around + 0.02));       // small figures stand out from what is behind them
                return saturate((sqrt(saturate(here * gain)) - 0.5) * 1.45 + 0.57);
            }

            half4 frag(v2f_img i) : SV_Target
            {
                const float Cell = 3.4;                                   // size of a dot, in points of the picture
                float2 px = i.uv * _MainTex_TexelSize.zw;
                float2 g = float2(px.x + px.y, px.x - px.y) * 0.70711 / Cell;   // the printer's screen lies at 45 degrees
                float2 mid = (floor(g) + 0.5) * Cell;
                float2 at = float2(mid.x + mid.y, mid.x - mid.y) * 0.70711 * _MainTex_TexelSize.xy;
                float gain = 0.25 / max(0.02, Bright(tex2Dlod(_MainTex, float4(0.5, 0.5, 0, 9)).rgb));
                float dark = 1 - Light(at, gain);
                float ink = smoothstep(-0.12, 0.12, sqrt(dark) * 0.74 - length(frac(g) - 0.5));
                float tone = lerp(1 - ink, Light(i.uv, gain), 0.7);             // some of the picture itself, or small faces are lost
                float3 c = lerp(float3(0.18, 0.13, 0.09), float3(0.93, 0.88, 0.76), tone);
                return half4(c * c * (c * 0.2 + 0.8), 1);                 // close enough to linear light
            }
            ENDHLSL
        }
    }
    Fallback Off
}
