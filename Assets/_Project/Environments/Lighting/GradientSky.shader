// Day and dusk sky: a vertical gradient with a warm glow around the sun. Below the horizon it is exactly the haze colour, so the
// fogged edge of the world blends in. Much cheaper than a scattering sky, and supports single-pass stereo.
Shader "Flight Sim/Gradient Sky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.1, 0.15, 0.35, 1)
        _Middle ("Middle", Color) = (0.4, 0.4, 0.55, 1)
        _GroundColor ("Horizon and haze", Color) = (0.6, 0.45, 0.45, 1)
        _Glow ("Sunset glow", Color) = (1, 0.5, 0.2, 1)
        _SunColor ("Sun disc", Color) = (1, 0.85, 0.6, 1)
        _SunSize ("Sun radius (degrees)", Range(0.2, 5)) = 1.2
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half4 _Zenith, _Middle, _GroundColor, _Glow, _SunColor;
            float _SunSize;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                // Exactly at the back. Unity puts a sky slightly in front of it, and with a near plane of 10 cm that was nearer than
                // all land beyond 13 km: the land vanished in the middle of the view and came back near its edge.
                #if defined(UNITY_REVERSED_Z)
                    o.pos.z = 0;
                #else
                    o.pos.z = o.pos.w;
                #endif
                o.dir = v.vertex.xyz;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir), s = normalize(_WorldSpaceLightPos0.xyz);
                float up = saturate(d.y);
                half3 c = lerp(_GroundColor.rgb, _Middle.rgb, smoothstep(0.0, 0.22, up));
                c = lerp(c, _Zenith.rgb, smoothstep(0.12, 0.85, up));

                // Glow hugs the horizon on the sun's side and fades to nothing at the horizon line itself.
                float towards = saturate(dot(normalize(d.xz + 1e-5), normalize(s.xz + 1e-5)) * 0.5 + 0.5);
                float above = saturate(d.y * 40.0);
                c = lerp(c, _Glow.rgb, pow(towards, 6.0) * exp(-up * 7.0) * above * 0.85);

                float cosine = dot(d, s), edge = cos(radians(_SunSize));
                c += _SunColor.rgb * (pow(saturate(cosine), 300.0) * 0.35 * above);
                c = lerp(c, _SunColor.rgb, smoothstep(edge - 0.00006, edge + 0.00006, cosine) * above);

                // A little noise hides banding on the headset's 8-bit display.
                c += (frac(sin(dot(i.pos.xy, float2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
