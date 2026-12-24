// Additive light patch lying on the road: headlight beams and pools of light under street lamps.
// The shape is computed, not painted, so it has no edges, blocks or banding however close the camera is.
Shader "TaxiEmpire/LightDecal"
{
    Properties
    {
        [HDR] _Color("Colour", Color) = (1, 0.9, 0.7, 1)
        [Toggle] _Beam("Headlight beam (off: round pool)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Beam;
            CBUFFER_END
            float _NightGlow;   // 0 by day, 1 at night

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fade : TEXCOORD1; float3 world : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.uv = v.uv;
                o.world = world;
                o.fade = _NightGlow * saturate(2.0 - distance(world, _WorldSpaceCameraPos) / 110.0);
                return o;
            }

            // a lamp on a pole: bright under it, falling off like real light does
            float Pool(float2 p)
            {
                float r2 = dot(p, p), edge = saturate(1.0 - r2), light = 1.0 / (1.0 + 3.2 * r2);
                return light * light * edge * edge;
            }

            // dipped headlamps: two cones that start apart and melt into one soft patch ahead
            float Beam(float2 uv)
            {
                float x = uv.x * 2.0 - 1.0, d = uv.y;
                float width = 0.10 + 0.44 * d, apart = 0.11;
                float2 side = (float2(x - apart, x + apart)) / width;
                float2 cones = exp(-side * side * 1.6);
                float along = smoothstep(0.0, 0.22, d) * pow(saturate(1.0 - d), 1.6);
                float edge = saturate(1.0 - x * x);
                return (cones.x + cones.y) * along * edge * edge;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 c = floor(p), f = p - c;
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + 1.0), f.x), f.y);
            }

            // the lit ground keeps the grain of the asphalt; the finest part fades before it could shimmer
            float Grain(float3 world)
            {
                float2 p = fmod(world.xz + 4096.0, 512.0);
                float fine = saturate(1.6 - max(length(ddx(p)), length(ddy(p))) * 45.0);
                return 0.80 + 0.22 * Noise(p * 0.9) + 0.18 * Noise(p * 3.7) + (Noise(p * 38.0) - 0.5) * 0.24 * fine;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float shape = _Beam > 0.5 ? Beam(i.uv) : Pool(i.uv * 2.0 - 1.0);
                return half4(_Color.rgb * (shape * i.fade * Grain(i.world)), 0);
            }
            ENDHLSL
        }
    }
}
