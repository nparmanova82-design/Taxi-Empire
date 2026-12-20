// Windscreen: clear glass that collects raindrops and is wiped clean by two blades.
// The wiped time is computed from the blade motion itself, so glass and wipers always agree.
Shader "TaxiEmpire/RainGlass"
{
    Properties
    {
        _Tint("Tint", Color) = (0.02, 0.03, 0.04, 0.10)
        _GlassSize("Width at base, width at top, height (m)", Vector) = (1.44, 1.12, 0.91, 0)
        _PivotA("Wiper A: x, y, length", Vector) = (-0.50, 0.03, 0.52, 0)
        _PivotB("Wiper B: x, y, length", Vector) = (0.08, 0.03, 0.50, 0)
        _Sweep("Sweep: rest angle, end angle (rad)", Vector) = (0.07, 1.78, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _GlassSize, _PivotA, _PivotB, _Sweep;
            CBUFFER_END
            float _GlassRain;      // 0..1, how fast drops arrive
            float _GlassWet;       // 0..1, water still on the glass
            float4 _WiperState;    // x: phase 0..1, y: period (s), z: seconds since the blades stopped, w: 1 while moving
            float _GlassRefract;   // 1 when the opaque texture is available
            float4 _RainSkyColor;  // what the drops reflect

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            float2 Hash2(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy);
            }

            // Seconds since a blade last crossed this point; large outside its reach.
            float SinceWiped(float2 p, float4 pivot)
            {
                float2 d = p - pivot.xy;
                float r = length(d), angle = atan2(d.y, d.x);
                float s = (angle - _Sweep.x) / (_Sweep.y - _Sweep.x);
                if (r < pivot.z * 0.14 || r > pivot.z || s < -0.02 || s > 1.0) return 1000.0;
                float sweep01 = acos(1.0 - 2.0 * saturate(s)) / TWO_PI;
                float since = min(frac(_WiperState.x - sweep01), frac(_WiperState.x - (1.0 - sweep01))) * _WiperState.y;
                return since + _WiperState.z;
            }

            // xy: surface slope, z: coverage. Drops appear one by one as amount grows.
            float3 Drops(float2 p, float size, float amount, float seed)
            {
                float2 g = p / size, cell = floor(g);
                float2 h = Hash2(cell + seed), k = Hash2(cell * 1.7 + seed + 19.0);
                float born = step(h.x, amount);
                float radius = (0.16 + 0.26 * k.x) * saturate((amount - h.x) * 5.0 + 0.35);
                float2 f = frac(g) - 0.5 - (k - 0.5) * 0.45;
                f.x *= 1.0 + 0.35 * k.y;
                float r = length(f) / max(radius, 1e-3);
                float inside = smoothstep(1.0, 0.80, r) * born;
                return float3(f / max(radius, 1e-3) * r * inside, inside);
            }

            // Drops running down in lanes, leaving a thin trail.
            float3 Runners(float2 p, float amount, float seed)
            {
                float lane = floor(p.x / 0.035);
                float2 h = Hash2(float2(lane, seed));
                float y = p.y + _Time.y * lerp(0.05, 0.16, h.y) + h.x;
                float row = floor(y / 0.42);
                float2 k = Hash2(float2(lane, row + seed));
                if (k.x > amount * 0.55) return 0;
                float2 f = float2(frac(p.x / 0.035) - 0.5 - sin(p.y * 42.0 + h.x * 6.0) * 0.16, frac(y / 0.42) - 0.2);
                float2 q = float2(f.x / 0.20, f.y / 0.028);
                float r = length(q);
                float inside = smoothstep(1.0, 0.75, r);
                float trail = smoothstep(0.13, 0.03, abs(f.x)) * step(0.0, f.y) * smoothstep(0.7, 0.0, f.y) * 0.35;
                return float3(q * r * inside + float2(f.x * 4.0 * trail, 0), max(inside, trail));
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                float fresnel = pow(1.0 - saturate(dot(n, view)), 4.0);
                half3 tint = _Tint.rgb + _RainSkyColor.rgb * fresnel * 0.25;
                float alpha = saturate(_Tint.a + fresnel * 0.22);

                float2 p = float2((i.uv.x - 0.5) * lerp(_GlassSize.x, _GlassSize.y, i.uv.y), i.uv.y * _GlassSize.z);
                float since = min(SinceWiped(p, _PivotA), SinceWiped(p, _PivotB));
                // in steady rain the glass fills again in about four seconds
                float water = _GlassWet * saturate(since * lerp(0.05, 0.30, _GlassRain));
                if (water < 0.01) return half4(tint, alpha);

                float3 a = Drops(p, 0.021, water, 1.0);
                float3 b = Drops(p + 0.37, 0.0105, water * 0.9, 5.0);
                float3 c = Runners(p, water, 11.0);
                float3 sum = a.z > 0.01 ? a : c.z > 0.4 ? c : b.z > 0.01 ? b : c;
                float cover = saturate(sum.z);
                if (cover < 0.01) return half4(tint, alpha);

                // a drop is a tiny lens: it shows the scene upside down, with a bright rim towards the light
                float2 slope = sum.xy;
                half3 fake = lerp(_RainSkyColor.rgb * 0.95, _RainSkyColor.rgb * 0.16, saturate(slope.y * 0.6 + 0.5));
                half3 color = fake;
                float dropAlpha = cover * 0.62;
                if (_GlassRefract > 0.5)
                {
                    float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                    half3 scene = SampleSceneColor(saturate(screen - slope * float2(0.045, 0.075) * cover));
                    color = lerp(scene, fake, 0.28);
                    dropAlpha = cover * 0.92;
                }
                color += _RainSkyColor.rgb * smoothstep(0.35, 0.95, -slope.y) * 0.30;
                color *= 1.0 - 0.30 * smoothstep(0.72, 1.0, length(slope));
                return half4(lerp(tint, color, cover), max(alpha, dropAlpha));
            }
            ENDHLSL
        }
    }
}
