// Cloud billboards. All clouds are one mesh: every corner carries its cloud's centre, and the vertex shader turns the card
// towards the player. Both eyes use the point between them, so a cloud looks the same in each and has no seam in VR.
// The texture holds light from the right (r), from above (g) and from the left (b), mixed by where the sun stands.
Shader "Flight Sim/Clouds"
{
    Properties
    {
        [NoScaleOffset] _Clouds ("Light right, top, left; density", 2D) = "white" {}
        _Opacity ("Opacity", Range(0, 1)) = 0.95
        _FadeStart ("Fade out from (m)", Float) = 26000
        _FadeEnd ("Gone at (m)", Float) = 36000
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-100" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            CBUFFER_START(UnityPerMaterial)
                half _Opacity;
                float _FadeStart, _FadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float3 centre : POSITION;
                float4 corner : TEXCOORD0;   // -1..1 across and up, then half width and half height in metres
                float2 uv : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 sunMix : TEXCOORD1;    // weights of the three light directions; w = opacity
                half4 haze : TEXCOORD2;      // haze colour and amount
                half3 glow : TEXCOORD3;      // light shining through thin edges
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                #if defined(USING_STEREO_MATRICES)
                    float3 eye = (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
                #else
                    float3 eye = _WorldSpaceCameraPos;
                #endif
                float3 centre = TransformObjectToWorld(v.centre);
                float3 to = centre - eye;
                float distance = max(length(to), 1.0);
                to /= distance;
                float3 right = normalize(cross(float3(0, 1, 0), to) + float3(1e-4, 0, 0));
                float3 up = cross(to, right);
                float3 p = centre + right * (v.corner.x * v.corner.z) + up * (v.corner.y * v.corner.w);
                o.position = TransformWorldToHClip(p);
                o.uv = v.uv;

                float3 sun = _MainLightPosition.xyz;
                float side = dot(sun, right);
                half3 mix = half3(max(side, 0), max(sun.y, 0) + 0.15, max(-side, 0));
                o.sunMix.rgb = mix / (mix.x + mix.y + mix.z);
                float behind = saturate(dot(sun, to));
                o.glow = _MainLightColor.rgb * pow(behind, 6.0) * 0.55;

                // Dissolve close clouds instead of flying through a flat card, and those almost straight above or below.
                float near = smoothstep(0.35, 1.15, distance / v.corner.z);
                float steep = 1.0 - smoothstep(0.85, 0.97, abs(to.y));
                float far = 1.0 - smoothstep(_FadeStart, _FadeEnd, distance);
                o.sunMix.w = _Opacity * near * steep * far;
                o.haze = half4(unity_FogColor.rgb, 1.0 - saturate(distance * unity_FogParams.z + unity_FogParams.w));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, i.uv);
                half lit = dot(c.rgb, i.sunMix.rgb);
                half3 colour = _MainLightColor.rgb * (lit * 0.85) + unity_AmbientSky.rgb * (0.35 + 0.35 * c.g);
                colour += i.glow * (1.0 - c.a);
                colour = lerp(colour, i.haze.rgb, i.haze.a);
                return half4(colour, c.a * i.sunMix.w);
            }
            ENDHLSL
        }
    }
}
