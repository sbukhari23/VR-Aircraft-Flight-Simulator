// The landing light on ground that is drawn with copies of Unity's own shaders (Flight Sim/Far Lit, Far Land). Include after
// AeroFog.hlsl and before URP's pass files: their lighting call is replaced by one that adds the lamps of World/SceneLamp.cs.
#ifndef AERO_LAMPS_LIT_INCLUDED
#define AERO_LAMPS_LIT_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "AeroLamps.hlsl"
half4 AeroFragmentPBR(InputData i, SurfaceData s)
{
    half4 c = UniversalFragmentPBR(i, s); c.rgb += s.albedo * AeroLamps(i.positionWS, i.normalWS); return c;
}
half4 AeroFragmentPBR(InputData i, half3 albedo, half metallic, half3 specular, half smoothness, half occlusion, half3 emission, half alpha)
{
    half4 c = UniversalFragmentPBR(i, albedo, metallic, specular, smoothness, occlusion, emission, alpha); c.rgb += albedo * AeroLamps(i.positionWS, i.normalWS); return c;
}
#define UniversalFragmentPBR AeroFragmentPBR
#endif
