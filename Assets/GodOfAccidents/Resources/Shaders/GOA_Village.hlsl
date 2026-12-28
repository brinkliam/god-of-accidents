// The village seen from above, drawn by VillageMap.cs: r = lamplight, g = shade at the foot of walls, b = how near a lane is,
// a = where nothing can grow.
#ifndef GOA_VILLAGE_INCLUDED
#define GOA_VILLAGE_INCLUDED

TEXTURE2D(_GOA_Village); SAMPLER(sampler_GOA_Village);
float4 _GOA_VillageArea;   // the corner (x, z), 1 / its size, and how strong the lamps burn right now (nothing by day)
half4 _GOA_Earth, _GOA_EarthDark, _GOA_Soil, _GOA_Paving;
half _GOA_Ploughed;        // how much of every field has been ploughed

float2 GoaVillageUV(float3 p) { return (p.xz - _GOA_VillageArea.xy) * _GOA_VillageArea.z; }

// how much of a spot the picture covers: 1 in the middle, 0 from its edge outwards
half GoaVillageCover(float2 uv) { float2 d = abs(uv - 0.5); return saturate((0.5 - max(d.x, d.y)) * 33.0); }

half3 GoaLampColour(half lamp, float y) { return half3(1.0, 0.55, 0.21) * (lamp * _GOA_VillageArea.w * saturate(1.3 - (y - 0.4) * 0.2)); }

// lamplight for anything that stands in the village
half3 GoaLamplight(float3 p)
{
    if (_GOA_VillageArea.w < 0.002) return 0;
    return GoaLampColour(SAMPLE_TEXTURE2D_LOD(_GOA_Village, sampler_GOA_Village, GoaVillageUV(p), 0).r, p.y);
}
#endif
