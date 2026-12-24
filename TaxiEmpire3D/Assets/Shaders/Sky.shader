// Sky with a sun, moon, stars and drifting clouds. All colours come from TimeOfDay and WeatherSystem.
Shader "TaxiEmpire/Sky"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex("Noise", 2D) = "gray" {}
        [HDR] _Zenith("Zenith", Color) = (0.16, 0.34, 0.72, 1)
        [HDR] _Horizon("Horizon", Color) = (0.6, 0.74, 0.9, 1)
        [HDR] _SunColor("Sun", Color) = (1, 0.95, 0.85, 1)
        [HDR] _CloudLight("Cloud light", Color) = (1, 1, 1, 1)
        [HDR] _CloudShade("Cloud shade", Color) = (0.5, 0.55, 0.62, 1)
        _SunDir("Sun direction", Vector) = (0, 1, 0, 0)
        _MoonDir("Moon direction", Vector) = (0, 1, 0, 0)
        _Coverage("Cloud coverage", Range(0, 1)) = 0.35
        _Stars("Stars", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _Zenith, _Horizon, _SunColor, _CloudLight, _CloudShade, _SunDir, _MoonDir;
            float _Coverage, _Stars;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Clouds(float2 uv)
            {
                float2 wind = _Time.y * float2(0.0016, 0.0007);
                float big = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv * 0.11 + wind, 0).r;
                float mid = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv * 0.31 - wind * 1.6, 0).g;
                float fine = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv * 0.9 + wind * 3.0, 0).g;
                return big * 0.62 + mid * 0.27 + fine * 0.11;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                float3 color = lerp(_Horizon.rgb, _Zenith.rgb, 1.0 - pow(1.0 - up, 3.2));

                float sun = dot(d, _SunDir.xyz);
                float sunAbove = smoothstep(-0.05, 0.03, _SunDir.y);
                color += _SunColor.rgb * (pow(saturate(sun), 8.0) * 0.14 + pow(saturate(sun), 90.0) * 0.35) * sunAbove;

                // stars and moon
                float3 cell = floor(d * 190.0);
                // a round dot in the middle of its cell; cells the sky only grazes stay empty
                float3 middle = cell + 0.5;
                float reach = length(middle);
                float dot01 = 1.0 - smoothstep(0.08, 0.34, length(d - middle / reach) * 190.0);
                float star = step(0.994, Hash(cell)) * step(abs(reach - 190.0), 0.35) * dot01 * Hash(cell + 7.0) * smoothstep(0.02, 0.25, d.y);
                float moon = smoothstep(0.99965, 0.9998, dot(d, _MoonDir.xyz));
                float moonGlow = pow(saturate(dot(d, _MoonDir.xyz)), 260.0) * 0.18;
                float3 night = (star * 0.9 + moon * float3(1.5, 1.5, 1.35) + moonGlow * float3(0.5, 0.6, 0.8)) * _Stars;

                float disc = smoothstep(0.99955, 0.99985, sun) * sunAbove;

                float cloud = 0.0;
                if (d.y > 0.015)
                {
                    float2 uv = d.xz / (d.y + 0.16);
                    float n = Clouds(uv);
                    float edge = lerp(0.66, 0.30, _Coverage);
                    cloud = smoothstep(edge, edge + 0.16, n);
                    float lit = saturate((n - Clouds(uv + _SunDir.xz * 0.16)) * 4.0 + 0.55);
                    float3 cloudColor = lerp(_CloudShade.rgb, _CloudLight.rgb, lit);
                    cloudColor += _SunColor.rgb * pow(saturate(sun), 12.0) * 0.25 * (1.0 - cloud * 0.6);
                    cloud *= smoothstep(0.015, 0.16, d.y);
                    color = lerp(color, cloudColor, cloud * 0.94);
                }
                color += (night + disc * _SunColor.rgb * 9.0) * (1.0 - cloud);
                // below the horizon the sky simply continues the haze
                color = lerp(color, _Horizon.rgb * 0.82, smoothstep(0.0, -0.12, d.y));
                return half4(max(color, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
}
