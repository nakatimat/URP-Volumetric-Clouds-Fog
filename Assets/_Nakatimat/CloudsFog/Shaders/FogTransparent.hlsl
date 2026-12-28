// The volumetric fog for transparent things. The fog of the screen is drawn before them, at the distance of the solid things behind,
// so each transparent shader adds the fog of its own distance:
//     #include "<path>/FogTransparent.hlsl"
//     color.rgb = ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);          // alpha blended
//     color.rgb = ApplyVolumetricFogAdditive(color.rgb, input.positionCS, input.positionWS);  // additive
// Include it after URP's Core.hlsl. With no fog on the camera the color comes back as it was.
// In Shader Graph use the Volumetric Fog sub graph, which calls the function at the end.
#ifndef NAKATIMAT_FOG_TRANSPARENT_INCLUDED
#define NAKATIMAT_FOG_TRANSPARENT_INCLUDED

#include "./SoftLimit.hlsl"

TEXTURE2D(_VolumetricFogForTransparents);       // the integrated grid: 64 slices side by side, 8 x 8
SAMPLER(sampler_VolumetricFog_linear_clamp);
float4 _VolumetricFogGrid;                      // tile width, tile height (cells), brightness limit, opacity
float4 _VolumetricFogRange;                     // near, far (view depth, metres)
float _VolumetricFogOn;

float4 VolumetricFogSlice(float2 screenUV, int slice)
{
    if (slice < 0)
    {
        return float4(0, 0, 0, 1);
    }
    float2 inside = clamp(screenUV, 0.5 / _VolumetricFogGrid.xy, 1.0 - 0.5 / _VolumetricFogGrid.xy);
    float2 atlas = (inside + float2((uint)slice % 8, (uint)slice / 8)) / 8.0;
    return SAMPLE_TEXTURE2D_LOD(_VolumetricFogForTransparents, sampler_VolumetricFog_linear_clamp, atlas, 0);
}

// rgb = light of the fog between the camera and this point, a = how much of what is behind still shows.
float4 VolumetricFogAtUV(float2 screenUV, float3 positionWS)
{
    if (_VolumetricFogOn < 0.5)
    {
        return float4(0, 0, 0, 1);
    }
    float depth = -TransformWorldToView(positionWS).z;
    float s = saturate((min(depth, _VolumetricFogRange.y) - _VolumetricFogRange.x) / (_VolumetricFogRange.y - _VolumetricFogRange.x));
    float z = sqrt(s) * 64.0 - 1.0;
    int low = (int)floor(z);
    float4 fog = lerp(VolumetricFogSlice(screenUV, low), VolumetricFogSlice(screenUV, min(low + 1, 63)), z - low);
    return float4(SoftLimit(fog.rgb, fog.a, _VolumetricFogGrid.z) * _VolumetricFogGrid.w, lerp(1.0, fog.a, _VolumetricFogGrid.w));
}

float4 VolumetricFogAt(float4 positionCS, float3 positionWS)
{
    return VolumetricFogAtUV(GetNormalizedScreenSpaceUV(positionCS), positionWS);
}

float3 ApplyVolumetricFog(float3 color, float4 positionCS, float3 positionWS)
{
    float4 fog = VolumetricFogAt(positionCS, positionWS);
    return color * fog.a + fog.rgb;
}

// Additive things only fade: the fog's own light is already on the screen behind them.
float3 ApplyVolumetricFogAdditive(float3 color, float4 positionCS, float3 positionWS)
{
    return color * VolumetricFogAt(positionCS, positionWS).a;
}

// For the Volumetric Fog sub graph (Shader Graph): the world position says both where on screen and how far.
void VolumetricFogForGraph_float(float3 Color, float3 PositionWS, out float3 Out)
{
#if defined(SHADERGRAPH_PREVIEW)
    Out = Color;
#else
    float4 fog = VolumetricFogAtUV(ComputeNormalizedDeviceCoordinates(PositionWS, UNITY_MATRIX_VP), PositionWS);
    Out = Color * fog.a + fog.rgb;
#endif
}

void VolumetricFogForGraph_half(half3 Color, float3 PositionWS, out half3 Out)
{
    float3 result;
    VolumetricFogForGraph_float(Color, PositionWS, result);
    Out = result;
}

#endif
