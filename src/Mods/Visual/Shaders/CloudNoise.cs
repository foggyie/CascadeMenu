using UnityEngine;

namespace NonsenseMenu.Mods.Visual.Shaders
{
    /// <summary>
    /// The 3D noise the volumetric clouds are made of: a tileable 64^3 texture,
    /// red = billowy cloud shapes (low-frequency fBm), green = fine detail used
    /// to erode the edges. Built once, the first time clouds are turned on.
    /// </summary>
    internal static class CloudNoise
    {
        private const int Size = 64;
        private static Texture3D _texture;

        internal static Texture3D Texture
        {
            get
            {
                if (_texture == null) _texture = Build();
                return _texture;
            }
        }

        private static Texture3D Build()
        {
            var data = new byte[Size * Size * Size * 2];
            int index = 0;
            for (int z = 0; z < Size; z++)
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float shape = Fbm(x, y, z, 4, 4);   // cells of 16, 8, 4, 2 voxels
                        float detail = Fbm(x, y, z, 16, 3); // cells of 4, 2, 1 voxels
                        // Puffier: push the shape noise toward the cloud tops.
                        shape = Mathf.Clamp01((shape - 0.25f) * 1.6f);
                        data[index++] = (byte)(shape * 255f);
                        data[index++] = (byte)(detail * 255f);
                    }
                }
            }

            var texture = new Texture3D(Size, Size, Size, TextureFormat.RG16, false)
            {
                name = "Nonsense Cloud Noise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixelData(data, 0);
            texture.Apply(false, true); // no CPU copy kept
            return texture;
        }

        /// <summary>Tileable fractal value noise in 0..1. <paramref name="cells"/> = lattice cells across the texture.</summary>
        private static float Fbm(int x, int y, int z, int cells, int octaves)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += amplitude * ValueNoise(x, y, z, cells);
                total += amplitude;
                amplitude *= 0.5f;
                cells *= 2;
            }
            return sum / total;
        }

        private static float ValueNoise(int x, int y, int z, int cells)
        {
            float scale = (float)cells / Size;
            float fx = x * scale, fy = y * scale, fz = z * scale;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy), z0 = Mathf.FloorToInt(fz);
            float tx = Smooth(fx - x0), ty = Smooth(fy - y0), tz = Smooth(fz - z0);

            float c000 = Hash(x0, y0, z0, cells), c100 = Hash(x0 + 1, y0, z0, cells);
            float c010 = Hash(x0, y0 + 1, z0, cells), c110 = Hash(x0 + 1, y0 + 1, z0, cells);
            float c001 = Hash(x0, y0, z0 + 1, cells), c101 = Hash(x0 + 1, y0, z0 + 1, cells);
            float c011 = Hash(x0, y0 + 1, z0 + 1, cells), c111 = Hash(x0 + 1, y0 + 1, z0 + 1, cells);

            float a = Mathf.Lerp(Mathf.Lerp(c000, c100, tx), Mathf.Lerp(c010, c110, tx), ty);
            float b = Mathf.Lerp(Mathf.Lerp(c001, c101, tx), Mathf.Lerp(c011, c111, tx), ty);
            return Mathf.Lerp(a, b, tz);
        }

        private static float Smooth(float t)
        {
            return t * t * (3f - 2f * t);
        }

        /// <summary>Lattice value, wrapped so the texture tiles seamlessly.</summary>
        private static float Hash(int x, int y, int z, int period)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            z = ((z % period) + period) % period;
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(period * 2654435761u);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
