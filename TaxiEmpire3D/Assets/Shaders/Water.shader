// The river: dark water with moving ripples that mirrors the sky and the banks (through the reflection probe) and glitters in the sun.
Shader "TaxiEmpire/Water"
{
    Properties
    {
        _NoiseTex("Noise", 2D) = "grey" {}
        _Deep("Deep water", Color) = (0.018, 0.060, 0.065, 1)
        _Shallow("Seen at a slant", Color) = (0.050, 0.120, 0.115, 1)
        _Flow("Flow (m/s)", Vector) = (0.7, 0.08, 0, 0)
        _Ripple("Ripple strength", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _NoiseTex_ST, _Deep, _Shallow, _Flow;
            float _Ripple;
            CBUFFER_END
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Height(float2 p)
            {
                float2 flow = _Flow.xy * _Time.y;
                return SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, (p - flow) * 0.045).r * 0.55
                     + SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, (p * float2(1.0, 1.3) - flow * 1.7) * 0.13).g * 0.30
                     + SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, (p + flow * float2(0.6, -2.0)) * 0.37).r * 0.15;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float3 toEye = _WorldSpaceCameraPos - i.positionWS;
                float far = length(toEye);
                float3 v = toEye / far;
                const float e = 0.35;
                float h = Height(p);
                float2 slope = float2(Height(p + float2(e, 0)) - h, Height(p + float2(0, e)) - h) / e;
                slope *= _Ripple / (1.0 + far * 0.012);
                float3 n = normalize(float3(-slope.x, 1.0, -slope.y));

                float facing = saturate(dot(n, v));
                float fresnel = 0.03 + 0.97 * pow(1.0 - facing, 5.0);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 light = SampleSH(n) + sun.color * saturate(sun.direction.y) * sun.shadowAttenuation * 0.7;
                float3 body = lerp(_Shallow.rgb, _Deep.rgb, facing) * light;
                float3 r = reflect(-v, n);
                r.y = abs(r.y);
                float3 sky = GlossyEnvironmentReflection(r, 0.12, 1.0);
                float glint = pow(saturate(dot(normalize(sun.direction + v), n)), 420.0) * 7.0 * sun.shadowAttenuation;
                float3 color = lerp(body, sky, fresnel) + sun.color * glint;
                color = MixFog(color, i.fog);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
