#ifndef TAXI_WET_GROUND_INCLUDED
#define TAXI_WET_GROUND_INCLUDED

// Set for the whole city by WeatherSystem.
float _Wetness;
float _RainAmount;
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
