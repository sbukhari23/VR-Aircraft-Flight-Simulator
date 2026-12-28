// Gradient sky with a sun disc and two drifting cloud layers; colours and cloud cover come from the weather.
Shader "AeroSim/Sky"
{
    Properties { _Noise ("Cloud noise", 2D) = "grey" {} }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            half4 _AeroSkyTop, _AeroSkyHorizon, _AeroSunColour, _AeroCloudLight, _AeroCloudDark, _AeroGround;
            float4 _AeroSunDir, _AeroCloud;   // cloud: cover 0..1, softness, night 0..1, -
            half3 Stars (float3 d)
            {
                // one star per occupied cell of a grid laid through the sky dome
                float3 p = d * 85, c = floor(p); float3 h = frac(sin(float3(dot(c, float3(127.1, 311.7, 74.7)), dot(c, float3(269.5, 183.3, 246.1)), dot(c, float3(113.5, 271.9, 124.6)))) * 43758.5453);
                float r = length(p - c - 0.5 - (h - 0.5) * 0.55); half lit = step(0.84, frac(h.x * 7.13 + h.y * 3.7));
                return lerp(half3(1, 0.86, 0.72), half3(0.75, 0.86, 1), h.z) * (lit * smoothstep(0.13, 0.03, r) * (0.15 + 0.85 * h.y * h.y));
            }
            struct A { float4 p : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 d : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert (A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.p = TransformObjectToHClip(i.p.xyz); o.p.z = UNITY_RAW_FAR_CLIP_VALUE * o.p.w; o.d = i.p.xyz; return o; }
            half4 frag (V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.d);
                half up = saturate(d.y);
                half3 c = lerp(_AeroSkyHorizon.rgb, _AeroSkyTop.rgb, 1 - pow(1 - up, 3.2));
                half s = saturate(dot(d, _AeroSunDir.xyz));
                half glow = pow(s, 24) * 0.25 + pow(s, 400) * 0.5 + smoothstep(0.99985, 0.99993, s) * 6;
                half clouds = 0;
                if (d.y > 0.01)
                {
                    float2 uv = d.xz / (d.y + 0.12);
                    float2 w = _Time.y * float2(0.0011, 0.0004);
                    half n = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv * 0.11 + w).r * 0.80 + SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv * 0.31 - w * 1.7).r * 0.20;
                    half n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv * 0.11 + w + _AeroSunDir.xz * 0.018).r;
                    half edge = 1.02 - _AeroCloud.x;
                    clouds = smoothstep(edge - _AeroCloud.y, edge + _AeroCloud.y, n) * saturate(d.y * 9);
                    half lit = saturate(0.62 + (n - n2) * 3.2 - clouds * 0.18);
                    half3 cc = lerp(_AeroCloudDark.rgb, _AeroCloudLight.rgb, lit) + _AeroSunColour.rgb * pow(s, 10) * 0.35 * (1 - clouds * 0.6);
                    c = lerp(c, lerp(_AeroSkyHorizon.rgb, cc, saturate(d.y * 4.5)), clouds * 0.96);
                }
                if (_AeroCloud.z > 0.01) c += Stars(d) * _AeroCloud.z * (1 - clouds) * saturate(d.y * 5);
                c += _AeroSunColour.rgb * glow * (1 - clouds);
                c += _AeroGround.z * (0.35 + 0.65 * clouds) * half3(0.75, 0.82, 1);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
