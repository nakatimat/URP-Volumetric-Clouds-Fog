# URP Volumetric Clouds & Fog

Raymarched volumetric clouds and volumetric fog for **Unity 6 (6000.3) + URP 17.3**, Render Graph.

[Português](README.pt-BR.md)

![Clouds and fog lit by a low sun](Docs/Images/colonnade.png)

![Light inside the colonnade](Docs/Images/interior.png)

## Features

**Clouds**
- One cloud layer between two altitudes, lit by the main light and the ambient light, so it follows the time of day.
- Weather presets (Clear, Fair, Cloudy, Overcast, Storm) with smooth transitions from code.
- Multiple-scattering approximation, silver lining, wind, quality levels.

**Fog**
- Light shafts from the main light's shadows.
- Point and spot lights glow in the fog (Forward+).
- Height falloff, drifting banks of fog, depth-aware filtering.
- Optional screen space god rays that hide behind geometry and clouds.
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

## Limitations

- Clouds are seen from below only, and do not cast shadows on the ground.
- Fog shafts need shadow maps: with Screen Space Shadows enabled there are none.
- Point and spot lights in the fog need Forward+ (or Deferred+).
- Transparent objects get the fog of what is behind them.
- No orthographic cameras, no Compatibility Mode, not tested in VR.

## References

All code here was written for this project. These publications and works guided it:

- A. Schneider, N. Vos, *The Real-time Volumetric Cloudscapes of Horizon: Zero Dawn*, SIGGRAPH 2015 (cloud layer, powder term).
- M. Wrenninge, C. Kulla, V. Lundqvist, *Oz: The Great and Volumetric*, SIGGRAPH 2013 (multiple-scattering octaves).
- S. Hillaire, *Physically Based and Unified Volumetric Rendering in Frostbite*, SIGGRAPH 2015 (scattering integration).
- K. Mitchell, *Volumetric Light Scattering as a Post-Process*, GPU Gems 3, chapter 13 ([link](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process)) (screen space god rays).
- L. Henyey, J. Greenstein, *Diffuse radiation in the galaxy*, 1941 (phase function).
- S. Worley, *A Cellular Texture Basis Function*, SIGGRAPH 1996 (cellular noise).
- J. Jimenez, *Next Generation Post Processing in Call of Duty: Advanced Warfare*, SIGGRAPH 2014 (interleaved gradient noise).
- [jiaozi158/UnityVolumetricCloudsURP](https://github.com/jiaozi158/UnityVolumetricCloudsURP), inspiration for doing clouds in URP (no code taken).

## License

[MIT](LICENSE.md)
