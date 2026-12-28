using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Clouds
{
    // Bakes the two noises the clouds are shaped with (one channel each):
    //   CloudsShape3D  128^3  value noise swollen by cellular noise (the "Perlin-Worley" of Schneider, 2015): the body of the clouds
    //   CloudsDetail3D  32^3  small cellular noise that eats into the edges
    // Both are equalised: every value from 0 to 1 is equally common, so "coverage" in the shader means a share of the sky and does
    // not depend on how the noise happens to be spread.
    public static class CloudsShapeNoiseGenerator
    {
        private const string Folder = "Assets/_Nakatimat/CloudsFog/Textures/";

        public static void Generate()
        {
            Save("CloudsShape3D", 128, Shape);
            Save("CloudsDetail3D", 32, Detail);
            AssetDatabase.SaveAssets();
        }

        private static float Shape(Vector3 p)
        {
            float billows = Fbm(p, 4, 4);
            float cells = (1f - Worley(p, 4)) * 0.625f + (1f - Worley(p, 8)) * 0.25f + (1f - Worley(p, 16)) * 0.125f;
            // Raises the floor of the billows by the cells, which rounds their outline.
            return Mathf.InverseLerp(cells - 1f, 1f, billows);
        }

        private static float Detail(Vector3 p)
        {
            return (1f - Worley(p, 4)) * 0.625f + (1f - Worley(p, 8)) * 0.375f;
        }

        private static void Save(string name, int size, System.Func<Vector3, float> noise)
        {
            var values = new float[size * size * size];
            Parallel.For(0, size, z =>
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        values[x + size * (y + size * z)] = noise(new Vector3(x, y, z) / size);
                    }
                }
            });

            var order = new int[values.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }
            var sorted = (float[])values.Clone();
            System.Array.Sort(sorted, order);
            var bytes = new byte[values.Length];
            for (int rank = 0; rank < order.Length; rank++)
            {
                bytes[order[rank]] = (byte)(rank * 256L / order.Length);
            }

            var texture = new Texture3D(size, size, size, TextureFormat.R8, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
            };
            texture.SetPixelData(bytes, 0);
            // Builds the smaller levels, used far away so the horizon does not sparkle.
            texture.Apply(true, false);

            string path = Folder + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(texture, existing);
                Object.DestroyImmediate(texture);
            }
            else
            {
                AssetDatabase.CreateAsset(texture, path);
            }
        }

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
            f = new Vector3(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y), f.z * f.z * (3f - 2f * f.z));
            float x00 = Mathf.Lerp(Lattice(i.x, i.y, i.z, period, seed), Lattice(i.x + 1, i.y, i.z, period, seed), f.x);
            float x10 = Mathf.Lerp(Lattice(i.x, i.y + 1, i.z, period, seed), Lattice(i.x + 1, i.y + 1, i.z, period, seed), f.x);
            float x01 = Mathf.Lerp(Lattice(i.x, i.y, i.z + 1, period, seed), Lattice(i.x + 1, i.y, i.z + 1, period, seed), f.x);
            float x11 = Mathf.Lerp(Lattice(i.x, i.y + 1, i.z + 1, period, seed), Lattice(i.x + 1, i.y + 1, i.z + 1, period, seed), f.x);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, f.y), Mathf.Lerp(x01, x11, f.y), f.z);
        }

        // Distance to the nearest random point (one in each cell), from 0 to about 1.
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
                        var point = new Vector3(cx + Lattice(cx, cy, cz, cells, 11), cy + Lattice(cx, cy, cz, cells, 23),
                            cz + Lattice(cx, cy, cz, cells, 37));
                        nearest = Mathf.Min(nearest, (point - x).sqrMagnitude);
                    }
                }
            }
            return Mathf.Clamp01(Mathf.Sqrt(nearest));
        }

        // A repeatable random number for a lattice point; the point wraps around "period", so the texture tiles.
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
