// Paved surfaces: flat colour, sun with shadows, sky light, scene lamps (landing light), wetness and snow from the weather.
Shader "AeroSim/Runway"
{
    Properties { _BaseColor ("Colour", Color) = (0.27, 0.31, 0.35, 1) _Noise ("Wear noise", 2D) = "grey" {} _Joint ("Joint strength", Float) = 0.3 _Layer ("Depth layer: lower lies on top", Float) = -20 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Offset 0, [_Layer]      // always above the grass, however far away; shoulders lie under the apron, the apron under the runway
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "AeroLamps.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor; float4 _Noise_ST; float _Layer; float _Joint;
            CBUFFER_END
            float4 _AeroOrigin;
            half4 _AeroGround;
            struct A { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 w : TEXCOORD0; half4 n : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(i.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = half4(TransformObjectToWorldNormal(i.n), 0);
                return o;
            }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 at = i.w.xyz + _AeroOrigin.xyz;      // the world may have been moved (WorldOrigin)
                half3 n = normalize(i.n.xyz), c = _BaseColor.rgb;
                // concrete slabs with sealed joints, fine grain, faint tyre dirt; everything finer than a pixel fades out
                float2 cell = at.xz / 7.5, px = fwidth(cell) + 1e-5;
                half near = saturate(1.6 - 6 * max(px.x, px.y));
                float2 edge = abs(frac(cell) - 0.5), id = floor(cell);
                half2 joint = saturate((edge - (0.5 - 0.006)) / px + 1);
                half tone = frac(sin(dot(fmod(id, 289), float2(12.99, 78.23))) * 437.58);
                c *= 1 + (tone - 0.5) * 0.10 * near;
                c *= 1 - _Joint * near * max(joint.x, joint.y);
                c *= 0.93 + 0.14 * SAMPLE_TEXTURE2D(_Noise, sampler_Noise, at.xz / 3.1).b;
                c *= 0.95 + 0.10 * SAMPLE_TEXTURE2D(_Noise, sampler_Noise, at.xz / 170).g;
                c = lerp(c, half3(0.80, 0.83, 0.88), _AeroGround.x * 0.35) * (1 - 0.35 * _AeroGround.y);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.w), i.w, half4(1, 1, 1, 1));
                half3 light = SampleSH(n) + sun.color * (saturate(dot(n, sun.direction)) * sun.shadowAttenuation) + _AeroGround.z * (0.4 + 0.6 * n.y) + AeroLamps(i.w, n);
                half fog = AeroFogFactor(i.w);   // per pixel: slabs are kilometres long
                return half4(MixFog(c * light, fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor; float4 _Noise_ST; float _Layer; float _Joint;
            CBUFFER_END
            struct A { float4 p : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.p = TransformObjectToHClip(i.p.xyz); return o; }
            half frag (V i) : SV_Target { return i.p.z; }
            ENDHLSL
        }
    }
}
