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

        /// <summary>Raw gradient noise in about [-1, 1] with its analytic derivative (d/dx, d/dy).</summary>
        public float PerlinD(float x, float y, out float dx, out float dy)
        {
            x += offsetX;
            y += offsetY;
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float xf = x - xi;
            float yf = y - yi;
            xi &= 255;
            yi &= 255;

            int aa = perm[perm[xi] + yi];
            int ab = perm[perm[xi] + yi + 1];
            int ba = perm[perm[xi + 1] + yi];
            int bb = perm[perm[xi + 1] + yi + 1];
            GradVector(aa, out float gax, out float gay);
            GradVector(ba, out float gbx, out float gby);
            GradVector(ab, out float gcx, out float gcy);
            GradVector(bb, out float gdx, out float gdy);

            float va = gax * xf + gay * yf;
            float vb = gbx * (xf - 1f) + gby * yf;
            float vc = gcx * xf + gcy * (yf - 1f);
            float vd = gdx * (xf - 1f) + gdy * (yf - 1f);

            float u = Fade(xf);
            float v = Fade(yf);
            float du = 30f * xf * xf * (xf * (xf - 2f) + 1f);
            float dv = 30f * yf * yf * (yf * (yf - 2f) + 1f);

            float k1 = vb - va;
            float k2 = vc - va;
            float k3 = va - vb - vc + vd;
            dx = gax + (gbx - gax) * u + (gcx - gax) * v + (gax - gbx - gcx + gdx) * u * v + du * (k1 + k3 * v);
            dy = gay + (gby - gay) * u + (gcy - gay) * v + (gay - gby - gcy + gdy) * u * v + dv * (k2 + k3 * u);
            return va + k1 * u + k2 * v + k3 * u * v;
        }

        /// <summary>
        /// "Eroded" fbm: every octave is damped by the slope accumulated so far, so steep flanks stay smooth and
        /// detail collects in gullies and on ridges, like weathered terrain. Returns roughly [-0.7, 0.7].
        /// </summary>
        public float Eroded(float x, float y, int octaves, float strength)
        {
            float value = 0f;
            float amplitude = 0.5f;
            float total = 0f;
            float sx = 0f;
            float sy = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float n = PerlinD(x, y, out float dx, out float dy) * 0.7f;
                sx += dx * 0.7f * amplitude * 2f;
                sy += dy * 0.7f * amplitude * 2f;
                value += amplitude * n / (1f + strength * (sx * sx + sy * sy));
                total += amplitude;
                x *= 2f;
                y *= 2f;
                amplitude *= 0.5f;
            }

            return value / total;
        }

        private static void GradVector(int hash, out float x, out float y)
        {
            switch (hash & 7)
            {
                case 0: x = 1f; y = 1f; return;
                case 1: x = -1f; y = 1f; return;
                case 2: x = 1f; y = -1f; return;
                case 3: x = -1f; y = -1f; return;
                case 4: x = 1f; y = 0f; return;
                case 5: x = -1f; y = 0f; return;
                case 6: x = 0f; y = 1f; return;
                default: x = 0f; y = -1f; return;
            }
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
