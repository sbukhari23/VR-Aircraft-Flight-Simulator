// Island terrain: baked colour map (with baked ambient occlusion) by world position, detail noise near the camera,
// strata on cliffs, Lambert sun + sky light, and a global snow/wetness level set by the weather.
Shader "AeroSim/Terrain"
{
    Properties
    {
        _ColourMap ("Colour map", 2D) = "grey" {}
        _Noise ("Detail noise", 2D) = "grey" {}
        _MapRect ("Map: x0, z0, size, -", Vector) = (0,0,48000,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "AeroLamps.hlsl"

            TEXTURE2D(_ColourMap); SAMPLER(sampler_ColourMap); TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                float4 _MapRect;
            CBUFFER_END
            float4 _AeroOrigin;
            half4 _AeroGround;   // x snow 0..1, y wetness 0..1, z lightning flash
            struct A { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 w : TEXCOORD0; half3 n : TEXCOORD1; half4 l : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(i.p.xyz); o.p = TransformWorldToHClip(o.w);
                o.n = TransformObjectToWorldNormal(i.n); o.l = half4(SampleSH(o.n), 0);
                return o;
            }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 at = i.w.xyz + _AeroOrigin.xyz;      // the world may have been moved (WorldOrigin)
                half3 c = SAMPLE_TEXTURE2D(_ColourMap, sampler_ColourMap, (at.xz - _MapRect.xy) / _MapRect.z).rgb;
                half3 n = normalize(i.n);
                half cliff = saturate((0.80 - n.y) * 4);
                float2 side = float2((at.x + at.z) * 0.6, i.w.y);
                half3 flat1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, at.xz / 900).rgb;
                half d1 = flat1.g, d2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, at.xz / 90).b;
                half3 rock = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, side / float2(640, 210)).rgb;     // layered cliffs
                half fine = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, side / float2(120, 38)).b;
                half strata = 0.5 + 0.5 * sin(i.w.y * 0.21 + rock.r * 9);
                d1 = lerp(d1, rock.g * 0.7 + strata * 0.35, cliff); d2 = lerp(d2, fine, cliff);
                half d3 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, at.xz / 14).g;
                c *= 0.45 + 0.55 * d1 + 0.5 * d2 + 0.12 * d3;
                half snow = _AeroGround.x * saturate((n.y - 0.62) * 5 + (d1 - 0.5) * 1.5);
                c = lerp(c, half3(0.86, 0.89, 0.94), snow * 0.9);
                c *= 1 - 0.35 * _AeroGround.y * (1 - snow);
                Light sun = GetMainLight();
                half3 light = i.l.rgb + sun.color * saturate(dot(n, sun.direction)) + _AeroGround.z * (0.4 + 0.6 * n.y) + AeroLamps(i.w, n);
                return half4(MixFog(c * light, AeroFogFactor(i.w)), 1);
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
                float4 _MapRect;
            CBUFFER_END
            struct A { float4 p : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.p = TransformObjectToHClip(i.p.xyz); return o; }
            half frag (V i) : SV_Target { return i.p.z; }
            ENDHLSL
        }
    }
}
