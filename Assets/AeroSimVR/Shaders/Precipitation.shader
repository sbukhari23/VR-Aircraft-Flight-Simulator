// Rain and snow around the camera: one static mesh of quads whose positions wrap inside a box that travels with the
// viewer. Streaks follow the motion of the drops relative to the aircraft. Nothing is drawn closer than the canopy.
Shader "AeroSim/Precipitation"
{
    Properties { _Box ("Box size (m)", Float) = 44 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+50" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Box;
            CBUFFER_END
            float4 _AeroPrecipOffset;   // xyz: distance fallen so far
            float4 _AeroPrecipStreak;   // xyz: streak vector (m), w: half width (m)
            half4 _AeroPrecipColour;
            struct A { float4 p : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; half3 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 cam = GetCameraPositionWS();
                float3 q = frac(i.p.xyz + (_AeroPrecipOffset.xyz - cam) / _Box) - 0.5;
                float3 c = cam + q * _Box, view = normalize(c - cam);
                float3 along = _AeroPrecipStreak.xyz;
                float len = max(length(along), 1e-3);
                float3 side = cross(along / len, view); side = normalize(side + 1e-4);
                float3 p = c + along * (i.uv.y - 0.5) + side * (i.uv.x - 0.5) * 2 * _AeroPrecipStreak.w;
                float dist = length(q) * _Box;
                o.p = TransformWorldToHClip(p);
                o.uv = half3(i.uv, saturate((dist - 3.2) * 0.8) * saturate((_Box * 0.5 - dist) * 0.25));
                return o;
            }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half2 q = i.uv.xy * 2 - 1;
                half a = saturate(1 - dot(q, q)) * i.uv.z;
                return half4(_AeroPrecipColour.rgb, _AeroPrecipColour.a * a);
            }
            ENDHLSL
        }
    }
}
