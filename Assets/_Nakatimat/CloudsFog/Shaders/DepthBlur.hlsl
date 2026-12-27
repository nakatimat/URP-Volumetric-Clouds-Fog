// A depth aware gaussian blur in one direction, shared by the clouds and the fog. It hides the grain of the raymarch without
// letting the picture bleed over the edges of the scene. Needs Core.hlsl and DeclareDepthTexture.hlsl before it.
#ifndef NAKATIMAT_DEPTH_BLUR_INCLUDED
#define NAKATIMAT_DEPTH_BLUR_INCLUDED

TEXTURE2D(_BlurSource);
SAMPLER(sampler_point_clamp);

// The blurred picture is the same size as the one being drawn, so one pixel step in uv is its texel.
float4 DepthBlur(float2 uv, float2 axis, int radius)
{
    float2 texel = float2(abs(ddx(uv.x)), abs(ddy(uv.y))) * axis;
    float centre = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
    float sigma = radius * 0.5;

    float4 total = 0.0;
    float totalWeight = 0.0;
    [loop]
    for (int i = -radius; i <= radius; i++)
    {
        float2 sampleUV = uv + texel * i;
        float depth = LinearEyeDepth(SampleSceneDepth(sampleUV), _ZBufferParams);
        float weight = exp(-(i * i) / (2.0 * sigma * sigma)) * exp(-abs(depth - centre) / (centre * 0.1));
        total += SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_point_clamp, sampleUV, 0) * weight;
        totalWeight += weight;
    }
    // The centre sample always weighs 1, so the total is never zero.
    return total / totalWeight;
}

#endif
