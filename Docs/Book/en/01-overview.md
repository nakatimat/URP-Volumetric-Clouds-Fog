# 1. Overview: what happens in one frame

[Contents](README.md) · [Next](02-noise.md)

## The idea

A normal object is a shell of triangles. Clouds and fog have no shell: they are **volume**, air with droplets in it. To draw them, the
shader walks in small steps along each ray leaving the camera and asks at every step:

1. How much matter is here?
2. How much light reaches this point?
3. How much of that light comes to the eye, and how much of what is behind still gets through?

This is **raymarching**. The rule that joins the steps is the Beer-Lambert law: after a distance $d$ through a medium of density
$\sigma$, this much of the light from behind is left:

$$T = e^{-\sigma d}$$

$T$ is the **transmittance** (1 = clear air, 0 = a wall).

Everything else in the project is about doing this **cheaply enough for a game** and **without noise in the picture**.

## The order of drawing

```mermaid
flowchart TD
    A[Cloud shadow<br/>sun cookie] --> B[Solid objects]
    B --> C[Sky]
    C --> D[Clouds: march, blur,<br/>history, composite]
    D --> E[Fog: cells, integration,<br/>composite, god rays]
    E --> F[Transparent objects<br/>each adds its own fog]
    F --> G[Post processing]
```

The order matters:

- The shadow comes **first**, because the ground needs it to be lit.
- Clouds come **after the sky** and only paint where the depth says "nothing here". So a mountain hides a cloud with an exact edge, even
  though the cloud picture is smaller than the screen.
- Fog comes **before transparent objects**, so each of them can use the fog of its own distance (chapter 5).

## Where things are

| File | What it does |
|---|---|
| `Shaders/VolumetricClouds.shader` | cloud march, blur, history, shadow and composite |
| `Shaders/VolumetricFog.shader` | fog lighting in cells, composite and god rays |
| `Shaders/FogIntegrate.compute` | adds the cells up from front to back |
| `Shaders/FogTransparent.hlsl` | fog function for transparent shaders |
| `Shaders/DepthBlur.hlsl`, `SoftLimit.hlsl` | edge aware blur and brightness limit |
| `Runtime/` | Render Graph passes, volumes, weather and quality |
| `Editor/` | baking of the noise textures |
