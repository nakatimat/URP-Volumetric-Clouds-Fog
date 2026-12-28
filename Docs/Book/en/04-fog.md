# 4. Fog and sun rays

[Previous](03-clouds.md) · [Contents](README.md) · [Next](05-shadows-and-transparents.md)

## Why not march per pixel

Fog is everywhere, near and far, and needs shadows and local lights. Marching per screen pixel would be expensive. Instead the view is
cut into a grid of **cells** (froxels, frustum shaped voxels):

- small screen tiles (6 pixels by default),
- times **64 depth slices**, thin near the camera and thick far away (Wronski, 2014):

$$z(s) = \text{near} + (\text{far} - \text{near})\, s^2$$

The 64 slices sit side by side in a 2D texture (8 × 8).

## Three stages

**1. Scattering.** For each cell: how much fog there is and how much light it sends to the camera.

```hlsl
float density = _FogShape.x * exp(-height * _FogShape.z);   // thicker low down
// drifting banks: multiply by a noise that moves with the wind
light = ambient + sun * shadow * cookie * phase + localLights;
```

The sun shadow is URP's own shadow map: **light shafts** between pillars and trees come from it.

**2. Integration (compute shader).** Adds the cells from front to back. Inside each step the fog dims the light it makes itself; the
energy conserving form (Hillaire, 2015) is:

```hlsl
float stepTransmittance = exp(-scatter.a * stepLength);
light += transmittance * (1.0 - stepTransmittance) * scatter.rgb / max(scatter.a, 0.00001);
transmittance *= stepTransmittance;
_FogIntegrated[at] = float4(light, transmittance);
```

Each slice then holds "everything between the camera and here".

**3. Composite.** Each pixel reads the grid at the depth of the scene. Because the read is per pixel, edges stay sharp.

## No grain

Every frame the cell is sampled at a different place (depth by the golden ratio, sideways by a quasi-random sequence) and mixed with the
previous frame, reprojected. Over time each cell "sees" many points.

## God rays

A separate screen space effect (Mitchell, GPU Gems 3): in a quarter size picture, each pixel takes 32 samples **toward the sun on
screen**, adding only sky. Where an object or a cloud is, nothing is added, and the rays appear by themselves. The result is applied with
a screen blend, which brightens without burning to white.
