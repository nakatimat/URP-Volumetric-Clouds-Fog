// Keeps the light of the clouds and the fog from burning to white. Colours below the knee are left exactly as they are; above it
// they roll off smoothly and never pass the limit. The hue is kept, because all three channels are scaled together.
#ifndef NAKATIMAT_SOFT_LIMIT_INCLUDED
#define NAKATIMAT_SOFT_LIMIT_INCLUDED

// "scattered" is the light of a medium that lets "transmittance" of what is behind it through. The limit is applied to the
// colour of the medium itself, so "medium + behind * transmittance" cannot pass the limit either, unless what is behind does.
float3 SoftLimit(float3 scattered, float transmittance, float limit)
{
    float opacity = max(1.0 - transmittance, 0.0001);
    float3 colour = scattered / opacity;
    float peak = max(colour.r, max(colour.g, colour.b));
    float knee = limit * 0.6;
    if (peak > knee)
    {
        float room = limit - knee;
        colour *= (knee + room * (1.0 - exp(-(peak - knee) / room))) / peak;
    }
    return colour * opacity;
}

#endif
