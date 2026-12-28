// Lamps seen from far away: one camera-facing glow per lamp that never gets smaller than about two pixels, so a runway can
// be seen at night from 15 km. Mesh from GameContent.LightMesh: POSITION = lamp centre, NORMAL = facing (zero = all round),
// COLOR = lamp colour, UV0 = corner xy, size (m), flash period (s, 0 = steady), UV1 = lit share of the period, phase,
// approach-path angle (degrees; the lamp is white above it and red below, 0 = plain lamp), flashes per period.
Shader "AeroSim/LightPoints"
{
    Properties
    {
        _DayLevel ("Brightness by day", Range(0,1)) = 0.35
        _MinAngle ("Smallest radius (radians)", Float) = 0.0021
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-100" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _DayLevel, _MinAngle;
            CBUFFER_END
            float4 _AeroCloud;   // z: night 0..1
            float _AeroDusk;     // 0..1, set by the airport's lighting
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; float4 uv : TEXCOORD0; float4 k : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; half3 c : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            half AeroClear(float fogFactor)     // 1 = no fog in between; URP's own function answers 0 when the scene has no fog
            {
            #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                return ComputeFogIntensity(fogFactor);
            #else
                return 1;
            #endif
            }
            V vert (A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w = TransformObjectToWorld(i.p.xyz), e = GetCameraPositionWS() - w; float dist = max(length(e), 0.01); e /= dist;
                half level = lerp(_DayLevel, 1, max(_AeroCloud.z, _AeroDusk));
                if (dot(i.n, i.n) > 0.01) level *= smoothstep(-0.12, 0.2, dot(TransformObjectToWorldDir(i.n), e));
                if (i.uv.w > 0) { float t = frac(_Time.y / i.uv.w + i.k.y); level *= t < i.k.x && frac(t / i.k.x * max(i.k.w, 1)) < 0.6 ? 1 : 0; }
                half3 c = i.c.rgb * i.c.rgb;
                if (i.k.z > 0) c = lerp(half3(1, 0.05, 0.02), half3(1, 0.95, 0.85), smoothstep(-0.05, 0.05, degrees(asin(clamp(e.y, -1, 1))) - i.k.z));
                float smallest = dist * _MinAngle, r = max(i.uv.z, smallest);
                level *= pow(saturate(i.uv.z / smallest), 0.35);                    // dims slowly with range
                level *= lerp(1, _AeroCloud.z > 0 || _AeroDusk > 0 ? 0.6 : 0.3, saturate((dist - 1500) / 6000));   // rows of lamps melt together far away
                float3 right = normalize(cross(float3(0, 1, 0), e) + float3(1e-5, 0, 0)), up = cross(e, right);
                w += e * min(0.25 + dist * 0.003, dist * 0.5) + (right * i.uv.x + up * i.uv.y) * r;     // slightly toward the eye, clear of its own housing
                o.p = TransformWorldToHClip(w);
                o.c = c * level * AeroClear(AeroFogFactor(w)); o.uv = i.uv.xy;
                return o;
            }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half q = saturate(1 - dot(i.uv, i.uv)), core = smoothstep(0.72, 0.95, q);
                return half4(i.c * (q * q * 0.7 + core) + core * 0.6 * dot(i.c, 0.33), 1);
            }
            ENDHLSL
        }
    }
}
