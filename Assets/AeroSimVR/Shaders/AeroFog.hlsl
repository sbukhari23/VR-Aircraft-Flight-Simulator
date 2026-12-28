// Haze by true distance from the eye (2026-12-27). Unity measures it straight ahead: a mountain 35 km away was hidden in the
// middle of the view and came out near its edge, so the far land changed in a square around the direction of view with every
// turn of the head. Include after Core.hlsl (and before URP's own pass files, whose haze it replaces).
#ifndef AERO_FOG_INCLUDED
#define AERO_FOG_INCLUDED
real AeroFogFactor(float3 positionWS) { return ComputeFogFactorZ0ToFar(distance(positionWS, GetCameraPositionWS())); }
#define InitializeInputDataFog(positionWS, vertexFactor) AeroFogFactor((positionWS).xyz)
#endif
