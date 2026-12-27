using UnityEditor;
using UnityEngine;

namespace Clouds
{
    // Bakes the noise the clouds and the fog are made of into a small 3D texture, so the shaders read it instead of computing it for every step of every
    // pixel. The texture repeats in all three directions (so it can be tiled across the whole sky) and has three channels:
    //   R  billowy shapes: value noise added up at three sizes (the big shapes of the clouds)
    //   G  fine value noise at two sizes (the small shapes that eat into the edges)
    //   B  round puffs: inverted cellular (Worley) noise, round shapes, kept for custom looks
    // The numbers are fixed by a seed, so generating it again gives the same texture. The package ships it already baked; call
    // Generate() from your own editor script only if you want to change it.
    public static class CloudsNoiseGenerator
    {
        public const string AssetPath = "Assets/_Nakatimat/CloudsFog/Textures/CloudsNoise3D.asset";
        private const int Size = 64;

        public static Texture3D Generate()
        {
            var colors = new Color32[Size * Size * Size];
            for (int z = 0; z < Size; z++)
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        var p = new Vector3(x, y, z) / Size;
                        float shape = Fbm(p, 4, 3);
                        float fine = Fbm(p, 8, 2);
                        float puff = 0.65f * (1f - Worley(p, 4)) + 0.35f * (1f - Worley(p, 8));
                        colors[x + Size * (y + Size * z)] = new Color32(To8(shape), To8(fine), To8(puff), 255);
                    }
                }
            }

            var texture = new Texture3D(Size, Size, Size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "CloudsNoise3D",
            };
            texture.SetPixels32(colors);
            texture.Apply(false, false);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AssetPath));
            var existing = AssetDatabase.LoadAssetAtPath<Texture3D>(AssetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(texture, existing);
                Object.DestroyImmediate(texture);
                texture = existing;
                EditorUtility.SetDirty(texture);
            }
            else
            {
                AssetDatabase.CreateAsset(texture, AssetPath);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Clouds noise: generated " + AssetPath + ".");
            return texture;
        }

        private static byte To8(float value)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
        }

        // Value noise added up at several sizes, from "cells" cells across the texture (each next one twice as many, half as strong).
        private static float Fbm(Vector3 p, int cells, int octaves)
        {
            float sum = 0f;
            float amplitude = 0.5f;
            float total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amplitude * ValueNoise(p * cells, cells, i);
                total += amplitude;
                cells *= 2;
                amplitude *= 0.5f;
            }
            return sum / total;
        }

        private static float ValueNoise(Vector3 x, int period, int seed)
        {
            var i = new Vector3Int(Mathf.FloorToInt(x.x), Mathf.FloorToInt(x.y), Mathf.FloorToInt(x.z));
            Vector3 f = x - new Vector3(i.x, i.y, i.z);
            f = new Vector3(Smooth(f.x), Smooth(f.y), Smooth(f.z));
            float c000 = Lattice(i.x, i.y, i.z, period, seed);
            float c100 = Lattice(i.x + 1, i.y, i.z, period, seed);
            float c010 = Lattice(i.x, i.y + 1, i.z, period, seed);
            float c110 = Lattice(i.x + 1, i.y + 1, i.z, period, seed);
            float c001 = Lattice(i.x, i.y, i.z + 1, period, seed);
            float c101 = Lattice(i.x + 1, i.y, i.z + 1, period, seed);
            float c011 = Lattice(i.x, i.y + 1, i.z + 1, period, seed);
            float c111 = Lattice(i.x + 1, i.y + 1, i.z + 1, period, seed);
            float x00 = Mathf.Lerp(c000, c100, f.x);
            float x10 = Mathf.Lerp(c010, c110, f.x);
            float x01 = Mathf.Lerp(c001, c101, f.x);
            float x11 = Mathf.Lerp(c011, c111, f.x);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, f.y), Mathf.Lerp(x01, x11, f.y), f.z);
        }

        private static float Smooth(float t)
        {
            return t * t * (3f - 2f * t);
        }

        // Cellular noise: the distance to the nearest of the random points (one in each cell), from 0 to about 1.
        private static float Worley(Vector3 p, int cells)
        {
            Vector3 x = p * cells;
            var cell = new Vector3Int(Mathf.FloorToInt(x.x), Mathf.FloorToInt(x.y), Mathf.FloorToInt(x.z));
            float nearest = 10f;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int cx = cell.x + dx;
                        int cy = cell.y + dy;
                        int cz = cell.z + dz;
                        var point = new Vector3(cx + Lattice(cx, cy, cz, cells, 11), cy + Lattice(cx, cy, cz, cells, 23), cz + Lattice(cx, cy, cz, cells, 37));
                        nearest = Mathf.Min(nearest, (point - x).magnitude);
                    }
                }
            }
            return Mathf.Clamp01(nearest);
        }

        // A repeatable random number from 0 to 1 for a lattice point; the point wraps around "period", so the texture tiles.
        private static float Lattice(int x, int y, int z, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            z = ((z % period) + period) % period;
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(seed * 2654435761u);
                h ^= h >> 13;
                h *= 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }
    }
}
