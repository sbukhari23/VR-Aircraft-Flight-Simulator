// Up to four spot lamps (landing light, apron floodlights) published by World/SceneLamp.cs. Evaluated per pixel by the
// terrain, scenery and runway shaders: cheaper than URP additional lights on Quest, no per-object limit, and the falloff is
// gentle enough to show the ground 200 m ahead without a white blob under the nose.
#ifndef AERO_LAMPS_INCLUDED
#define AERO_LAMPS_INCLUDED
float4 _AeroLampPos[4];   // world position, range (m)
float4 _AeroLampDir[4];   // direction, cosine of the outer half angle
float4 _AeroLampCol[4];   // linear colour x intensity, cosine of the inner half angle
float _AeroLampCount;

half3 AeroLamps (float3 w, half3 n)
{
    half3 sum = 0;
    int count = (int)_AeroLampCount;
    for (int i = 0; i < count; i++)
    {
        float3 d = w - _AeroLampPos[i].xyz; float r = max(length(d), 0.01); d /= r;
        half cone = smoothstep(_AeroLampDir[i].w, _AeroLampCol[i].w, dot(d, _AeroLampDir[i].xyz));
        float q = r / _AeroLampPos[i].w, fade = saturate(1 - q * q);
        sum += _AeroLampCol[i].rgb * (cone * fade * fade / (1 + 30 * q * q) * (0.35 + 0.65 * saturate(-dot(n, (half3)d))));
    }
    return sum;
}
#endif
