# 3. Clouds: marching through the sky

[Previous](02-noise.md) · [Contents](README.md) · [Next](04-fog.md)

## A layer on a ball

Clouds live between two altitudes. A flat layer would never meet the horizon, so it is treated as a shell on a huge ball (600 km
radius): away from the camera the altitude gains a $d^2 / 2R$ term and clouds **come down to the horizon**.

For each sky pixel the shader finds where the ray enters and leaves the layer and splits that stretch into steps. Grazing rays cross
kilometres, so the stretch is capped at 8 km.

## Density

```hlsl
float profile = smoothstep(0.0, 0.1, height01) * smoothstep(1.0, 0.35, height01);  // flat bottom, thinning top
float threshold = 1.0 - coverage * 0.75;
float density = saturate((shape * profile - threshold) / max(1.0 - threshold, 0.05) * 2.4);
```

Then the detail **subtracts** from the edges, one way at the bottom (wisps) and inverted higher up (round puffs). Above 0.9 coverage the
threshold drops on purpose so the sky can **close**.

## Light

At each point inside a cloud the shader takes a few more steps **toward the sun** to find how much cloud is in the way (the optical
depth $\tau$).

Beer-Lambert alone would leave the middle black. Real clouds scatter light many times inside. The approximation (Wrenninge, 2013) adds
three versions of the same formula, each reaching deeper and weighing less:

$$E(\tau) = \frac{\sum_{i=0}^{2} 0.5^{\,i}\; e^{-\tau\, 0.5^{\,i}}}{1.75}$$

Also:

- **Powder** (Schneider): $1 - e^{-2\tau}$ darkens thin edges facing the sun and gives volume.
- **Henyey-Greenstein phase:** light scatters mostly forward. One lobe forward and one back make the **silver lining** when the sun is
  behind the cloud.
- **Ambient:** sky colour on top, ground colour below, so the shaded side is not flat.

## Joining the steps

```hlsl
float stepAbsorbed = 1.0 - exp(-density * Extinction * stepLength);
scattered += transmittance * stepAbsorbed * light;
transmittance *= 1.0 - stepAbsorbed;
if (transmittance < 0.01) break;   // nothing behind is visible any more
```

The output is light (`rgb`) and transmittance (`a`). The composite uses `Blend One SrcAlpha`: **cloud + sky × transmittance**.

## Making it cheap and clean

| Technique | What it does |
|---|---|
| Smaller picture | marched at half (or quarter) resolution |
| Jitter | each pixel starts at a different offset, changing every frame (Jimenez, 2014) |
| Depth aware blur | smooths the grain without bleeding over scene edges |
| History | 92% of the previous picture, moved to where the cloud is now |

History helps the most: over frames it adds up samples a single frame could not afford. The shader finds where that piece of cloud was
on screen before (camera **and** wind moved) and **clamps** the old colour to the range of its current neighbours, so nothing trails.

## Brightness limit

`SoftLimit` compresses only what is above 60% of the limit and scales the three channels together, keeping the hue. It works with or
without tone mapping.

## Quality

| Level | Steps | Light steps | Smallest divisor | Detail |
|---|---|---|---|---|
| Low | 12 | 2 | 1/4 | no |
| Medium | 20 | 3 | 1/2 | yes |
| High | the Volume's | the Volume's | the Volume's | yes |
