// The combiner glass as a window: anything drawn by the HUD is visible only where the line of sight from the eye that renders
// it passes through the glass, so symbols and letters slide out of view behind the frame. Set by HudRenderer as globals.
#ifndef AERO_HUD_WINDOW
#define AERO_HUD_WINDOW

// Combiner window (world space): centre (w = 1 enables the clip), right axis (w = half width), up axis (w = half height).
float4 _AeroHudWinCentre;
float4 _AeroHudWinRight;
float4 _AeroHudWinUp;
// glass outline (symmetric, convex): outward normal (|x|, y) and distance of each edge; count 0 = plain rectangle
float4 _AeroHudWinEdge[16];
float _AeroHudWinEdges;

void AeroHudClip(float3 positionWS)
{
    if (_AeroHudWinCentre.w < 0.5) return;
    float3 cam = GetCameraPositionWS();
    float3 d = positionWS - cam;
    float3 n = cross(_AeroHudWinRight.xyz, _AeroHudWinUp.xyz);
    float denom = dot(d, n);
    float t = dot(_AeroHudWinCentre.xyz - cam, n) / (abs(denom) > 1e-6 ? denom : 1e-6);
    float3 l = cam + d * t - _AeroHudWinCentre.xyz;
    float2 q = float2(abs(dot(l, _AeroHudWinRight.xyz)), dot(l, _AeroHudWinUp.xyz));
    float inside = min(_AeroHudWinRight.w - q.x, _AeroHudWinUp.w - abs(q.y));
    if (_AeroHudWinEdges > 0.5)
    {
        inside = 1.0;
        for (int e = 0; e < 16; e++) inside = min(inside, _AeroHudWinEdge[e].z - dot(q, _AeroHudWinEdge[e].xy));
    }
    clip(t > 0.0 ? inside : -1.0);        // numbers lie on the glass (t = 1), symbols of things outside far behind it
}
#endif
