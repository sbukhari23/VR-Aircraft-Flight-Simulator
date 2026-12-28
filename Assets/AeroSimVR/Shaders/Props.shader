// Vertex-coloured scenery (buildings, trees, bridge, targets). Vertex alpha below 0.5 marks a light: drawn at full
// brightness. Sun + sky light, fog, snow on upward faces, lightning flash.
Shader "AeroSim/Props"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1) _Layer ("Depth layer (paint on paving: negative)", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Offset 0, [_Layer]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "AeroLamps.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint; float _Layer;
            CBUFFER_END
            half4 _AeroGround;
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; half4 c : TEXCOORD0; float3 w : TEXCOORD1; half3 n : TEXCOORD2; half3 albedo : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(i.p.xyz); o.p = TransformWorldToHClip(o.w);
                half3 n = TransformObjectToWorldNormal(i.n); o.n = n; Light sun = GetMainLight();
                i.c.rgb *= i.c.rgb;      // colours are authored as seen on screen
                half3 c = lerp(i.c.rgb * _Tint.rgb, half3(0.86, 0.89, 0.94), _AeroGround.x * saturate(n.y * 1.4 - 0.2) * 0.85);
                o.albedo = i.c.a < 0.5 ? 0 : c;
                half3 lit = c * (SampleSH(n) + sun.color * saturate(dot(n, sun.direction)) + _AeroGround.z * (0.4 + 0.6 * n.y));
                o.c = half4(i.c.a < 0.5 ? i.c.rgb * 1.3 : lit, AeroFogFactor(o.w));
                return o;
            }
            half4 frag (V i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(MixFog(i.c.rgb + i.albedo * AeroLamps(i.w, normalize(i.n)), i.c.a), 1); }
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
                half4 _Tint; float _Layer;
            CBUFFER_END
            struct A { float4 p : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.p = TransformObjectToHClip(i.p.xyz); return o; }
            half frag (V i) : SV_Target { return i.p.z; }
            ENDHLSL
        }
    }
}
