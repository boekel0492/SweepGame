using UnityEngine;

namespace Sweep.WorldGen
{
    public sealed class WorldNoise
    {
        private readonly int[] perm = new int[512];
        private readonly float offsetX;
        private readonly float offsetY;

        public WorldNoise(int seed)
        {
            System.Random random = new System.Random(seed);
            int[] source = new int[256];
            for (int i = 0; i < 256; i++)
            {
                source[i] = i;
            }

            for (int i = 255; i > 0; i--)
            {
                int j = random.Next(i + 1);
                int swap = source[i];
                source[i] = source[j];
                source[j] = swap;
            }

            for (int i = 0; i < 512; i++)
            {
                perm[i] = source[i & 255];
            }

            offsetX = (float)(random.NextDouble() * 10000.0);
            offsetY = (float)(random.NextDouble() * 10000.0);
        }

        public float Perlin(float x, float y)
        {
            x += offsetX;
            y += offsetY;
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float xf = x - xi;
            float yf = y - yi;
            xi &= 255;
            yi &= 255;

            float u = Fade(xf);
            float v = Fade(yf);

            int aa = perm[perm[xi] + yi];
            int ab = perm[perm[xi] + yi + 1];
            int ba = perm[perm[xi + 1] + yi];
            int bb = perm[perm[xi + 1] + yi + 1];

            float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1f, yf), u);
            float x2 = Lerp(Grad(ab, xf, yf - 1f), Grad(bb, xf - 1f, yf - 1f), u);
            return Lerp(x1, x2, v) * 0.5f + 0.5f;
        }

        public float Fbm(float x, float y, int octaves)
        {
            float value = 0f;
            float amplitude = 0.5f;
            float total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                value += Perlin(x, y) * amplitude;
                total += amplitude;
                x *= 2.03f;
                y *= 2.03f;
                amplitude *= 0.5f;
            }

            return value / total;
        }

        public float Ridged(float x, float y, int octaves)
        {
            float value = 0f;
            float amplitude = 0.5f;
            float total = 0f;
            float weight = 1f;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(Perlin(x, y) * 2f - 1f);
                n *= n * weight;
                weight = Mathf.Clamp01(n * 1.6f);
                value += n * amplitude;
                total += amplitude;
                x *= 2.07f;
                y *= 2.07f;
                amplitude *= 0.5f;
            }

            return value / total;
        }

        public static uint Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u;
                h ^= (uint)x * 0x85EBCA6Bu;
                h = (h << 13) | (h >> 19);
                h ^= (uint)y * 0xC2B2AE35u;
                h *= 0x27D4EB2Fu;
                h ^= h >> 15;
                h *= 0x165667B1u;
                h ^= h >> 13;
                return h;
            }
        }

        public static float Hash01(int x, int y, int seed)
        {
            return (Hash(x, y, seed) & 0xFFFFFF) / 16777216f;
        }

        private static float Fade(float t)
        {
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        private float Grad(int hash, float x, float y)
        {
            switch (hash & 7)
            {
                case 0: return x + y;
                case 1: return -x + y;
                case 2: return x - y;
                case 3: return -x - y;
                case 4: return x;
                case 5: return -x;
                case 6: return y;
                default: return -y;
            }
        }
    }
}
