#ifndef TAXI_WET_GROUND_INCLUDED
#define TAXI_WET_GROUND_INCLUDED

// Set for the whole city by WeatherSystem.
float _Wetness;
float _RainAmount;
float _Snow;
TEXTURE2D(_WetNoise); SAMPLER(sampler_WetNoise);

// One expanding ring per cell; returns the slope of the water surface.
float2 RippleSlope(float2 p, float seed)
{
    float2 cell = floor(p), f = frac(p) - 0.5;
    float2 h = frac(sin(float2(dot(cell, float2(127.1, 311.7)), dot(cell, float2(269.5, 183.3))) + seed) * 43758.5453);
    float age = frac(_Time.y * 1.3 + h.x);
    f += (h - 0.5) * 0.5;
    float r = length(f) + 1e-4;
    float wave = sin((r - age * 0.45) * 62.0) * smoothstep(0.09, 0.0, abs(r - age * 0.45)) * (1.0 - age);
    return f / r * wave;
}

// Snow settles in patches on flat ground first, then covers it; wheels keep the middle of each lane darker.
void ApplySnow(float3 positionWS, float3 geometryNormal, inout SurfaceData surface, inout InputData inputData)
{
    float s = _Snow * saturate(geometryNormal.y * 4.0 - 2.6);
    if (s < 0.004) return;
    float n = SAMPLE_TEXTURE2D(_WetNoise, sampler_WetNoise, positionWS.xz * 0.043).r * 0.65
            + SAMPLE_TEXTURE2D(_WetNoise, sampler_WetNoise, positionWS.xz * 0.27).g * 0.35;
    float t = 1.08 - s;
    float cover = smoothstep(t - 0.12, t + 0.12, n);
    // tyre tracks: two bands in each lane, 1.6 m apart, following the street grid
    // (streets every 80 m at x, z = 40 + 80k with an even number of junctions; lanes 3 m either side of the middle)
    float2 lane = abs(frac(positionWS.xz / 80.0) * 80.0 - 40.0);
    float2 road = step(lane, 6.2);
    float2 wheel = smoothstep(0.55, 0.15, abs(abs(lane - 3.0) - 0.8));
    float tracks = saturate(max(road.x * wheel.x * (1.0 - road.y), road.y * wheel.y * (1.0 - road.x)));
    // the carriageway (below the kerb) is driven on all day: grey slush, the wheel tracks almost bare
    float street = step(positionWS.y, 0.06);
    tracks *= street;   // nobody drives on the walking streets
    cover *= 1.0 - tracks * lerp(0.75, 0.95, street);
    cover *= lerp(1.0, 0.72 + 0.2 * n, street);
    float3 fresh = float3(0.86, 0.88, 0.93) * lerp(0.92, 1.0, n);
    float3 slush = float3(0.40, 0.41, 0.44) * lerp(0.85, 1.1, n);
    float3 snow = lerp(fresh, slush, street * (0.7 + tracks * 0.3));
    surface.albedo = lerp(surface.albedo, snow, cover);
    surface.smoothness = lerp(surface.smoothness, 0.32, cover);
    surface.metallic = lerp(surface.metallic, 0.0, cover);
    surface.occlusion = lerp(surface.occlusion, 1.0, cover);
    inputData.normalWS = normalize(lerp(inputData.normalWS, float3(0, 1, 0), cover * 0.8));
}

void ApplyWetness(float3 positionWS, float3 geometryNormal, inout SurfaceData surface, inout InputData inputData)
{
    float wet = _Wetness * saturate(geometryNormal.y * 4.0 - 2.6);
    if (wet < 0.004) return;

    float3 n = SAMPLE_TEXTURE2D(_WetNoise, sampler_WetNoise, positionWS.xz * 0.021).rgb;
    float level = n.r * 0.75 + SAMPLE_TEXTURE2D(_WetNoise, sampler_WetNoise, positionWS.xz * 0.083).g * 0.25;
    float puddle = smoothstep(0.50, 0.40, level) * smoothstep(0.35, 0.95, wet);

    surface.albedo *= lerp(1.0, 0.52, wet * 0.9);
    surface.smoothness = lerp(surface.smoothness, lerp(0.74, 0.97, puddle), wet);
    surface.occlusion = lerp(surface.occlusion, 1.0, puddle);

    float2 slope = 0;
    float near = saturate(1.0 - distance(positionWS, _WorldSpaceCameraPos) / 34.0);
    if (near > 0.0 && _RainAmount > 0.01)
        slope = (RippleSlope(positionWS.xz * 2.1, 0.0) + RippleSlope(positionWS.xz * 3.3 + 7.7, 3.1)) * 0.22 * near * _RainAmount;
    float3 water = normalize(float3(slope.x, 1.0, slope.y));
    inputData.normalWS = normalize(lerp(inputData.normalWS, water, saturate(puddle + wet * 0.45)));
}

void WetGroundFragment(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeStandardLitSurfaceData(input.uv, surfaceData);

    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    ApplyWetness(input.positionWS, input.normalWS, surfaceData, inputData);
    ApplySnow(input.positionWS, input.normalWS, surfaceData, inputData);
    InitializeBakedGIData(input, inputData);

    half4 color = UniversalFragmentPBR(inputData, surfaceData,
        IsSpecularSetup(), UseSpecularHighlights(), UseAlphaPremultiply(),
        UseClearCoat() || UseClearCoatMap(), ReceiveShadows(), IsSurfaceTypeTransparent(), UseEnvironmentReflections());
    color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent());
    outColor = color;

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
