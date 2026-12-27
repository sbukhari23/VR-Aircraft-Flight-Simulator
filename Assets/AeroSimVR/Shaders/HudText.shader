// HUD letters: TextMesh Pro's distance field atlas, drawn on top like the HUD lines and cut at the edge of the combiner glass
// (AeroHudWindow.hlsl), so a number that is half behind the frame is seen by half. TextMesh Pro's own shader can only show a
// label whole or not at all. The width of the edge comes from the screen, so the letters stay sharp at any distance.
Shader "AeroSim/HudText"
{
    Properties
    {
        _MainTex ("Font Atlas", 2D) = "white" {}
        _FaceColor ("Face Colour", Color) = (1, 1, 1, 1)
        _FaceDilate ("Face Dilate", Range(-1, 1)) = 0
        [HideInInspector] _OutlineWidth ("Outline Thickness (read by TextMesh Pro, not drawn)", Range(0, 1)) = 0
        [HideInInspector] _OutlineSoftness ("Outline Softness (read by TextMesh Pro, not drawn)", Range(0, 1)) = 0
        [HideInInspector] _GradientScale ("Gradient Scale", Float) = 5
        [HideInInspector] _TextureWidth ("Texture Width", Float) = 512
        [HideInInspector] _TextureHeight ("Texture Height", Float) = 512
        [HideInInspector] _WeightNormal ("Weight Normal", Float) = 0
        [HideInInspector] _WeightBold ("Weight Bold", Float) = 0.5
        [HideInInspector] _ScaleRatioA ("Scale RatioA", Float) = 1
        [HideInInspector] _ScaleRatioB ("Scale RatioB", Float) = 1
        [HideInInspector] _ScaleRatioC ("Scale RatioC", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "HudText"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AeroHudWindow.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                half4 _FaceColor;
                float _FaceDilate, _OutlineWidth, _OutlineSoftness, _GradientScale, _TextureWidth, _TextureHeight, _WeightNormal, _WeightBold, _ScaleRatioA, _ScaleRatioB, _ScaleRatioC;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 colour : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 colour : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.colour = i.colour * _FaceColor;
                o.uv = i.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 step = fwidth(i.uv * _MainTex_TexelSize.zw);             // atlas texels per screen pixel (before the clip: needs neighbours)
                float field = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                AeroHudClip(i.positionWS);
                // the field runs from 0 to 1 over twice the gradient scale, with the edge of the letter at one half
                float pixels = 2.0 * _GradientScale / max(0.5 * (step.x + step.y), 1e-4);
                half a = saturate((field - 0.5 + 0.5 * _FaceDilate * _ScaleRatioA) * pixels + 0.5);
                return half4(i.colour.rgb, i.colour.a * a);
            }
            ENDHLSL
        }
    }
}
