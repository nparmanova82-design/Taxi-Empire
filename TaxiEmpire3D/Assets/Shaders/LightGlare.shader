// The round glow the eye sees around a lit lamp. Every lamp is four vertices in one point; they are spread here
// towards the camera, so lamps of a whole district can be one mesh. The normal is the way the lamp shines.
Shader "TaxiEmpire/LightGlare"
{
    Properties
    {
        [HDR] _Color("Colour", Color) = (1, 0.9, 0.7, 1)
        _Size("Radius, metres", Float) = 1
        _Grow("Extra radius per metre of distance", Float) = 0.004
        _From("Seen from this side on (cosine)", Range(-1, 1)) = 0
        _Full("Full strength from here (cosine)", Range(-1, 1)) = 0.9
        _Day("Strength by day", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Size, _Grow, _From, _Full, _Day;
            CBUFFER_END
            float _NightGlow;   // 0 by day, 1 at night

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; float2 fadeFog : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                float3 to = _WorldSpaceCameraPos - world;
                float away = max(length(to), 0.001);
                to /= away;
                float seen = smoothstep(_From, _Full, dot(TransformObjectToWorldNormal(v.normalOS), to));
                float radius = _Size + _Grow * away;
                o.at = v.uv * 2.0 - 1.0;
                world += to * min(0.25, away * 0.3);   // in front of the lamp's own glass
                world += (UNITY_MATRIX_V[0].xyz * o.at.x + UNITY_MATRIX_V[1].xyz * o.at.y) * radius;
                o.positionCS = TransformWorldToHClip(world);
                o.fadeFog = float2(seen * lerp(_Day, 1.0, _NightGlow) * saturate(away - 0.6), ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float r2 = dot(i.at, i.at), edge = saturate(1.0 - r2);
                float glow = (exp(-r2 * 70.0) + 0.22 * exp(-r2 * 14.0) + 0.05 * exp(-r2 * 3.0)) * edge * edge;
                float3 light = MixFogColor(_Color.rgb * glow * i.fadeFog.x, float3(0, 0, 0), i.fadeFog.y);
                return half4(light, 0);
            }
            ENDHLSL
        }
    }
}
