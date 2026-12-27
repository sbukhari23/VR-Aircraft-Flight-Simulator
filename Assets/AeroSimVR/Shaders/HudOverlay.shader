// HUD symbology overlay for the collimated HUD (HudRenderer pushes the symbology out to ~40 m). Drawn after all
// geometry with ZTest Always so terrain or buildings in front of the far symbols cannot hide them.
// 2026-12-10: every fragment is clipped to the combiner glass as seen from the eye that renders it (per eye in
// single-pass instanced stereo): the ray from the eye to the far symbol must pass through the glass rectangle, so the
// symbology is only ever visible through the HUD glass, like a real combiner, whatever the head position.
// The window is set by HudRenderer as globals; _AeroHudWinCentre.w = 0 turns the clip off.
// URP, single-pass instanced stereo safe (Quest). Unlit, one colour.
Shader "AeroSim/HudOverlay"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.35, 1, 0.45, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "HudOverlay"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            // Combiner window (world space): centre (w = 1 enables the clip), right axis (w = half width),
            // up axis (w = half height).
            float4 _AeroHudWinCentre;
            float4 _AeroHudWinRight;
            float4 _AeroHudWinUp;
            // glass outline (symmetric, convex): outward normal (|x|, y) and distance of each edge; count 0 = plain rectangle
            float4 _AeroHudWinEdge[16];
            float _AeroHudWinEdges;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_AeroHudWinCentre.w > 0.5)
                {
                    float3 cam = GetCameraPositionWS();
                    float3 d = i.positionWS - cam;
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
                    clip(t > 0.0 && t < 1.0 ? inside : -1.0);
                }
                return _BaseColor;
            }
            ENDHLSL
        }
    }
}
