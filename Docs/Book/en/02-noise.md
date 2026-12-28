# 2. The noises that shape the clouds

[Previous](01-overview.md) · [Contents](README.md) · [Next](03-clouds.md)

## Why bake

3D noise is expensive to compute, and the march asks for density millions of times per frame. So the noise is computed **once**, in the
editor, and stored in 3D textures that tile in all directions. At run time the shader only reads it.

## Two ingredients

- **Value noise at several scales (fBm):** soft blobs. The "body".
- **Cellular noise (Worley, 1996):** distance to the nearest random point. Inverted, it gives round puffs, the cauliflower of clouds.

The main shape (`CloudsShape3D`, 128³) is fBm with its floor raised by the cells, the **Perlin-Worley** of Schneider (2015):

```csharp
float billows = Fbm(p, 4, 4);
float cells = (1f - Worley(p, 4)) * 0.625f + (1f - Worley(p, 8)) * 0.25f + (1f - Worley(p, 16)) * 0.125f;
return Mathf.InverseLerp(cells - 1f, 1f, billows);
```

The detail (`CloudsDetail3D`, 32³) is small cellular noise used to **eat into the edges**. The fog has its own texture,
`CloudsNoise3D` (64³).

## The equalisation trick

Added up noise bunches in the middle: almost every value is near 0.5. A "sky coverage" slider would then do nothing over much of its
range and then change everything at once.

The fix is to **equalise**: sort all values and replace each by its rank. After that every value from 0 to 1 is equally common, and
"coverage" means **a share of the sky**.

```csharp
System.Array.Sort(sorted, order);
for (int rank = 0; rank < order.Length; rank++)
{
    bytes[order[rank]] = (byte)(rank * 256L / order.Length);
}
```

## Mip levels

The texture keeps smaller versions. Far away the shader reads a smaller one; without it the horizon sparkles, because one march step
jumps over many details.
