# 5. Cloud shadows and fog on transparent objects

[Previous](04-fog.md) · [Contents](README.md) · [Next](06-problems-and-fixes.md)

## Cloud shadows

URP allows a **cookie** on the main light: a texture that filters the sunlight. URP's materials and the terrain already follow it by
themselves. So it is enough to draw the clouds into it.

Each pixel of the texture (512², covering 6 km) is **one ray toward the sun**. The shader crosses the cloud layer in 12 steps with the
same density function as the sky (without fine detail) and stores how much light gets through:

```hlsl
origin -= toSun * (origin.y / toSun.y);          // the ground point of this ray
origin.xz *= _CloudsShadowSetup.w;               // patches smaller than the clouds, if asked
float start = bottom / toSun.y;
// ... add the density up ...
float through = exp(-depth * Extinction * 2.0 * _CloudsLight.z);
return lerp(1.0, through, strength * height);
```

The fog reads the cookie too, so the air darkens under a cloud. A custom shader uses `SampleMainLightCookie(positionWS)` with the
`_LIGHT_COOKIES` keyword.

## Fog on transparent objects

Fog is applied using the **scene depth**, and glass writes no depth. Drawn after it, the fog used the distance of what was **behind**
the glass: a close pane with a mountain behind was as hazy as the mountain.

The fix has two parts:

1. The fog is now drawn **before** transparent objects, and the integrated grid stays available as a global texture.
2. Each transparent shader reads the grid **at its own distance**:

```hlsl
#include "Assets/_Nakatimat/CloudsFog/Shaders/FogTransparent.hlsl"
color.rgb = ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);
```

Additive things (glows) use `ApplyVolumetricFogAdditive`: they only fade, because the fog's light is already on screen behind them.

**The cost:** a transparent shader that does not call it gets no fog. Two ready examples come with the project
(`nakatimat/Fog/Particle` and `nakatimat/Fog/Glass`), and `Before Transparents` restores the old behaviour.

### How it was checked

A **solid** black square and a **transparent** black square at the same distance must receive the same fog (brightness, in a thick test
fog):

| Distance | Solid | Transparent |
|---|---|---|
| 5 m | 0.028 | 0.038 |
| 20 m | 0.081 | 0.087 |
| 70 m | 0.121 | 0.122 |

The small difference up close is the glass's own reflection.
