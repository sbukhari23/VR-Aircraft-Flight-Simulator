// Sea, lake and river: scrolling ripples, sky reflection by view angle, sun glitter.
Shader "AeroSim/Water"
{
    Properties
    {
        _Noise ("Ripple noise", 2D) = "grey" {}
        _Deep ("Deep colour", Color) = (0.03, 0.12, 0.16, 1)
        _Flow ("Flow (m/s xz)", Vector) = (1.5, 0.8, 0, 0)
        [Toggle] _Backdrop ("Backdrop: behind everything (the sea)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep; float4 _Flow; float _Backdrop;
            CBUFFER_END
            float4 _AeroOrigin;
            half4 _AeroSkyTop, _AeroSkyHorizon, _AeroGround;
            struct A { float4 p : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float4 w : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w.xyz = TransformObjectToWorld(i.p.xyz); o.p = TransformWorldToHClip(o.w.xyz); o.w.w = 0;
                // The sea lies just in front of the sky's depth: land is cut at the water line, so nothing has to be hidden by it, and
                // the 24-bit depth of the headset cannot make it flicker through low ground.
                if (_Backdrop > 0.5)
                #if UNITY_REVERSED_Z
                    o.p.z = 3e-7 * o.p.w;
                #else
                    o.p.z = (1 - 3e-7) * o.p.w;
                #endif
                return o;
            }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 at = i.w.xyz + _AeroOrigin.xyz;      // the world may have been moved (WorldOrigin)
                float3 v = GetWorldSpaceViewDir(i.w.xyz); float dist = length(v); v /= dist;
                float2 t = _Time.y * _Flow.xy;
                half3 a = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, (at.xz + t) / 95).rgb - 0.5, b = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, (at.zx - t.yx * 1.3) / 610).rgb - 0.5;
                half k = saturate(900 / dist);
                half3 n = normalize(half3((a.g + a.b) * 0.35 * k + b.g * 0.25, 1, (a.b - a.r) * 0.35 * k + b.r * 0.25));
                half f = 0.04 + 0.96 * pow(1 - saturate(dot(n, v)), 5);
                half3 r = reflect(-v, n);
                half3 sky = lerp(_AeroSkyHorizon.rgb, _AeroSkyTop.rgb, saturate(r.y * 1.6));
                Light sun = GetMainLight();
                half3 c = lerp(_Deep.rgb * (SampleSH(half3(0,1,0)) + sun.color * 0.5), sky, f);
                c += sun.color * pow(saturate(dot(r, sun.direction)), 180) * 1.6 + _AeroGround.z * 0.25;
                half fog = AeroFogFactor(i.w.xyz);   // per pixel: the sea is a few huge triangles
                return half4(MixFog(c, fog), 1);
            }
            ENDHLSL
        }
    }
}
