// Vertex-coloured, optionally textured unlit sprite for particles, trails, plumes, tracers and the tactical page.
// Blend mode comes from the material. URP, single-pass instanced stereo safe.
Shader "AeroSim/FX"
{
    Properties
    {
        _BaseMap ("Sprite", 2D) = "white" {}
        [HDR] _Tint ("Tint", Color) = (1,1,1,1)
        _Lit ("Follow sky brightness", Range(0,1)) = 0
        _FogKeep ("Fog: 1 = blend to fog colour, 0 = fade out", Range(0,1)) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Src ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Dst", Float) = 10
        [Enum(Off,0,On,1)] _ZW ("ZWrite", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZT ("ZTest", Float) = 4
        _NearFade ("Fades out nearer than this, metres (0 = never)", Float) = 0
        _Bias ("Depth bias (negative = toward the eye)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Blend [_Src] [_Dst]
            ZWrite [_ZW]
            ZTest [_ZT]
            Cull [_Cull]
            Offset [_Bias], [_Bias]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _Tint; half _Lit, _FogKeep; float _NearFade;
            CBUFFER_END
            half4 _AeroAmbient;
            struct A { float4 p : POSITION; half4 c : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; half4 c : COLOR; float3 uv : TEXCOORD0; half near : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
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
                o.p = TransformObjectToHClip(i.p.xyz); o.c = i.c * _Tint; o.near = _NearFade > 0 ? saturate((distance(TransformObjectToWorld(i.p.xyz), GetCameraPositionWS()) - 4) / _NearFade) : 1; o.uv = float3(TRANSFORM_TEX(i.uv, _BaseMap), AeroFogFactor(TransformObjectToWorld(i.p.xyz)));
                return o;
            }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy) * i.c;
                c.rgb *= lerp(1, _AeroAmbient.rgb, _Lit);
                half clear = AeroClear(i.uv.z);
                c.rgb = lerp(lerp(c.rgb, unity_FogColor.rgb, _FogKeep), c.rgb, clear);
                c.a *= lerp(clear, 1, _FogKeep);
                c.a *= i.near;
                return c;
            }
            ENDHLSL
        }
    }
}
