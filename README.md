# URP Volumetric Clouds & Fog

## BRING UNITY HDRP INTO YOUR URP PROJECT!

*HDRP-style volumetric clouds and fog, written from scratch for URP. No HDRP code; not affiliated with Unity.*

Raymarched volumetric clouds and volumetric fog for **Unity 6 (6000.3) + URP 17.3**, Render Graph.

[Português](README.pt-BR.md) · [**Website with demos**](https://nakatimat.github.io/URP-Volumetric-Clouds-Fog/) · [**Technical document**](https://github.com/nakatimat/URP-Volumetric-Clouds-Fog/wiki)

![Clouds and fog lit by a low sun](Docs/Images/colonnade.png)

![Light inside the colonnade](Docs/Images/interior.png)

## Features

**Clouds**
- One cloud layer between two altitudes, lit by the main light and the ambient light, so it follows the time of day.
- Weather presets (Clear, Fair, Cloudy, Overcast, Storm) with smooth transitions from code.
- Multiple-scattering approximation, silver lining, wind, quality levels.
- Rounded shapes with detail erosion, smoothed over frames.
- Cloud shadows that drift over the ground and the fog.

**Fog**
- Light shafts from the main light's shadows.
- Point and spot lights glow in the fog (Forward+).
- Height falloff, drifting banks of fog, depth-aware filtering.
- Optional screen space god rays that hide behind geometry and clouds.
- Transparent objects receive the fog of their own distance.
- A low ground fog that bodies push around and that jumps and blows send rolling.
- `Max Brightness` keeps clouds and fog from burning to white, with or without tone mapping.

## Install

The project is the source code itself. Clone the repository, open it in Unity 6000.3 and load `Assets/Scenes/Demo.unity`.

```
git clone https://github.com/nakatimat/URP-Volumetric-Clouds-Fog.git
```

To use it in your game, copy the `Assets/_Nakatimat/CloudsFog` folder into your URP project and change anything you like.

## Use

1. On your URP Renderer asset, add **Volumetric Clouds Renderer Feature** and/or **Volumetric Fog Renderer Feature**.
2. In a global Volume, add **nakatimat > Volumetric Clouds** and/or **nakatimat > Volumetric Fog**.
3. Tick the override checkbox of each value you want to change.

Weather from code:

```csharp
// CloudsWeather component on the same GameObject as the Volume
Clouds.CloudsWeather.Instance.SetWeather(Clouds.CloudsWeatherType.Storm, 20f);
```

Quality from a graphics menu:

```csharp
Clouds.CloudsQuality.Level = Clouds.CloudsQualityLevel.Medium;
```

## Cloud shadows

The clouds shade the ground and the fog through the sun's light cookie, so URP's own materials and the terrain follow them by
themselves. In the cloud Volume, `Shadow Strength` sets how dark (0 turns it off) and `Shadow Size` the size of the patches: 0 follows
the clouds of the sky. A small map may need smaller clouds (`Cloud Size`), or patches of their own size that no longer match the sky.

Custom shaders sample it with URP's `SampleMainLightCookie(positionWS)` and the `_LIGHT_COOKIES` keyword. Light cookies must be on in
the URP asset. A sun that already has a cookie of yours is left alone.

## Fog on transparent objects

The fog is drawn before the transparent objects, and each one adds the fog of its own distance. Ready to use:

- **Material:** shader `nakatimat/Fog/Transparent` (material `Fog_Transparent`), alpha blended or additive.
- **Particles:** shader `nakatimat/Fog/Particle` (material `Fog_Particle`). `Lit`, `Blending` and `Torn edges` cover sparks to spray.
- **Shader Graph:** put the `Volumetric Fog` sub graph between your color and the `Base Color` output of a transparent Unlit graph.
- **Glass:** `nakatimat/Fog/Glass`.

Or add it to your own shader, after URP's `Core.hlsl`:

```hlsl
#include "Assets/_Nakatimat/CloudsFog/Shaders/FogTransparent.hlsl"

color.rgb = ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);          // alpha blended
color.rgb = ApplyVolumetricFogAdditive(color.rgb, input.positionCS, input.positionWS);  // additive
```

Transparent shaders without it get no fog. If your scene depends on the fog being drawn over them, turn `Before Transparents` off in
the Volumetric Fog renderer feature.

## Interactive ground fog

A low layer of fog that is pushed by what moves through it, simulated on the graphics card. Press Play in the demo scene to watch a
ball walk through it.

1. Put an **Interactive Fog** component (nakatimat > Fog) on an object at floor height. `Size` is the box the fog lives in.
2. Stir it: **Fog Body Disturber** on a character (drag the bones in, both hands can share one part) or **Fog Disturber** on a single
   object.
3. Send a ring from code, for a jump or a heavy hit:

```csharp
fog.Burst(position, radius, strength);
```

| Setting | What it changes |
|---|---|
| `Coverage`, `Bank Size` | how much of the floor has fog, and how wide the patches are |
| `Density`, `Layer Height`, `Wisps` | how thick, how tall and how torn it looks |
| `Drag`, `Heap` | how far a body carries the fog, and how much piles up ahead of it |
| `Clearing`, `Refill` | how much thins behind a body, and how fast it returns |

It needs the **Volumetric Fog Renderer Feature** and takes its light and color from the same `VolumetricFogVolume`. For open
ground, `Follow` keeps the box on the player, `Terrain` lays the fog on the hills and `Mask` marks where it may stand.

## Limitations

- Clouds are seen from below only.
- Point and spot lights in the fog need Forward+ (or Deferred+).
- Transparent objects get fog only with shaders that ask for it.
- The fog needs compute shader support.
- Interactive fog: one box per scene, no obstacles in the simulation (rings cross pillars), and transparent objects do not receive it.
- No orthographic cameras, no Compatibility Mode, not tested in VR.

## References

All code here was written for this project. These publications and works guided it:

- A. Schneider, N. Vos, *The Real-time Volumetric Cloudscapes of Horizon: Zero Dawn*, SIGGRAPH 2015 (cloud layer, powder term).
- M. Wrenninge, C. Kulla, V. Lundqvist, *Oz: The Great and Volumetric*, SIGGRAPH 2013 (multiple-scattering octaves).
- S. Hillaire, *Physically Based and Unified Volumetric Rendering in Frostbite*, SIGGRAPH 2015 (scattering integration).
- K. Mitchell, *Volumetric Light Scattering as a Post-Process*, GPU Gems 3, chapter 13 ([link](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process)) (screen space god rays).
- B. Wronski, *Volumetric Fog: Unified Compute Shader Based Solution to Atmospheric Scattering*, SIGGRAPH 2014 (froxel fog).
- L. Henyey, J. Greenstein, *Diffuse radiation in the galaxy*, 1941 (phase function).
- S. Worley, *A Cellular Texture Basis Function*, SIGGRAPH 1996 (cellular noise).
- J. Jimenez, *Next Generation Post Processing in Call of Duty: Advanced Warfare*, SIGGRAPH 2014 (interleaved gradient noise).
- [jiaozi158/UnityVolumetricCloudsURP](https://github.com/jiaozi158/UnityVolumetricCloudsURP), inspiration for doing clouds in URP (no code taken).

## Join in

Fork it, study it, break it and make it better. Issues and pull requests are welcome, beginners included: see
[CONTRIBUTING](CONTRIBUTING.md#english) for ideas to start with. If it helped you, a star helps others find it.

## License

[MIT](LICENSE.md)
