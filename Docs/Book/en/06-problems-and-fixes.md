# 6. Problems we hit and how they were solved

[Previous](05-shadows-and-transparents.md) · [Contents](README.md)

This is the part technical articles usually skip.

## Clouds not round enough, and grainy
**Cause:** a single noise, and every frame started from nothing.
**Fix:** separate shape and detail noises (equalised Perlin-Worley), a curved horizon and accumulation over frames.

## Fog was expensive to add up
**Cause:** summing slices in a pixel shader makes every cell start over from the camera.
**Fix:** a compute shader walks each column **once**.

## The cloud shadow existed but could not be seen
On a 400 m island, reading the texture only over the playable area, every point was **1.00** (full sun).
**Cause:** 3 km clouds are bigger than the whole map.
**Fix:** a separate patch size (`Shadow Size`), or smaller sky clouds.
**Lesson:** check the number **where the player is**, not the average of the whole texture.

## The shadow looked very weak
**Cause:** it only removes direct sunlight, and with a low sun much of the brightness comes from the sky.
**Fix:** a shadow core darker than the inside of the cloud itself. An artistic choice, not a physical one.

## Small patches rushing past
**Cause:** patches shrunk 15 times but moving at the same wind speed.
**Fix:** do not shrink the wind with them, so their speed drops by the same factor.
**Trade-off:** with their own size, patches are no longer the shadow of the cloud you see. With `Shadow Size` 0 they are again.

## Smaller clouds darkened the whole map
To make shadow and sky match, clouds went from 3 km to 800 m, and the area was then **in shade 84% of the time**.
**Cause:** with the sun at 19°, each ray crosses many small clouds at a slant.
**Fix:** a thinner layer (300 m instead of 900 m): about 49% shade.

## "Screen Space Shadows removes the light shafts"
This was listed as a limitation. It did not hold up: URP changes how shadows are read only while drawing solid objects and **restores
it before** the fog is drawn, and the shafts measured the same with the option on and off. The line left the README.
**Lesson:** limitations need testing too.

## What the shadow costs
Between **0.1 and 0.2 ms** per frame at 1920×1080 on an RTX 3060, measured in the editor, alternating on and off, 150 frames each.

## Still missing
- Clouds seen from inside or above.
- Orthographic cameras, Compatibility Mode and VR.
