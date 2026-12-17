using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Paints the top-down map of a generated island from its world data: ground layers, forests,
    /// water, roads, hill shading and contour lines. Rendered on a worker thread once per world, then
    /// uploaded to a texture the first time the map is opened.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class WorldMapImage
    {
        public const int Resolution = 2048;
        private const float ContourStep = 25f;

        private static readonly Color[] LayerColors =
        {
            new Color32(104, 116, 68, 255),  // Grass
            new Color32(138, 130, 84, 255),  // DryGrass
            new Color32(84, 90, 58, 255),    // ForestFloor
            new Color32(122, 102, 76, 255),  // Dirt
            new Color32(196, 180, 138, 255), // Sand
            new Color32(128, 124, 116, 255), // Rock
            new Color32(88, 102, 62, 255),   // Moss
            new Color32(228, 232, 236, 255)  // Snow
        };

        private static readonly Color ForestColor = new Color32(52, 68, 40, 255);
        private static readonly Color SnowForestColor = new Color32(78, 94, 86, 255);
        private static readonly Color ShallowSea = new Color32(82, 128, 132, 255);
        private static readonly Color DeepSea = new Color32(30, 60, 80, 255);
        private static readonly Color RiverColor = new Color32(70, 114, 130, 255);
        private static readonly Color LakeColor = new Color32(58, 100, 122, 255);
        private static readonly Color PavedColor = new Color32(62, 60, 58, 255);
        private static readonly Color PavedEdge = new Color32(38, 37, 36, 255);
        private static readonly Color TrailColor = new Color32(150, 128, 94, 255);

        private static WorldData pendingData;
        private static Task<Color32[]> task;
        private static WorldData textureData;
        private static Texture2D texture;

        /// <summary>Starts painting the map in the background (no-op if already done for this world).</summary>
        public static void Prepare(WorldData data)
        {
            if (data == null || data == pendingData)
            {
                return;
            }

            pendingData = data;
            task = Task.Run(() => Render(data, Resolution));
        }

        /// <summary>The finished map texture, or null while it is still being painted.</summary>
        public static Texture2D TryGet(WorldData data)
        {
            if (data == null)
            {
                return null;
            }

            if (textureData == data && texture != null)
            {
                return texture;
            }

            Prepare(data);
            if (task == null || !task.IsCompleted)
            {
                return null;
            }

            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogException(task.Exception);
                pendingData = null;
                return null;
            }

            if (texture != null)
            {
                UnityEngine.Object.Destroy(texture);
            }

            texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, true)
            {
                name = "WorldMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(task.Result);
            texture.Apply(true, true);
            textureData = data;
            task = null;
            return texture;
        }

        private static Color32[] Render(WorldData data, int n)
        {
            float size = data.Size;
            float half = size * 0.5f;
            float cell = size / n;
            float sea = data.SeaLevel;

            float[] heights = new float[n * n];
            Parallel.For(0, n, j =>
            {
                float z = (j + 0.5f) * cell - half;
                for (int i = 0; i < n; i++)
                {
                    heights[j * n + i] = WorldGenerator.SampleHeight(data, (i + 0.5f) * cell - half, z);
                }
            });

            float[] forest = ForestDensity(data, n / 4);
            int forestN = n / 4;

            Color32[] pixels = new Color32[n * n];
            int alphaN = data.Alphas != null ? data.Alphas.GetLength(0) : 0;
            int layers = data.Alphas != null ? Mathf.Min(data.Alphas.GetLength(2), LayerColors.Length) : 0;
            Vector3 light = new Vector3(-0.55f, 0.75f, 0.55f).normalized;

            Parallel.For(0, n, j =>
            {
                float z = (j + 0.5f) * cell - half;
                for (int i = 0; i < n; i++)
                {
                    float x = (i + 0.5f) * cell - half;
                    float h = heights[j * n + i];
                    Color color;

                    if (h < sea)
                    {
                        float depth = sea - h;
                        color = Color.Lerp(ShallowSea, DeepSea, Smooth(0f, 16f, depth));
                        pixels[j * n + i] = color;
                        continue;
                    }

                    // Ground layers.
                    color = Color.black;
                    float snow = 0f;
                    if (alphaN > 0)
                    {
                        int ax = Mathf.Min(alphaN - 1, i * alphaN / n);
                        int az = Mathf.Min(alphaN - 1, j * alphaN / n);
                        float total = 0f;
                        for (int l = 0; l < layers; l++)
                        {
                            float w = data.Alphas[az, ax, l];
                            color += LayerColors[l] * w;
                            total += w;
                        }

                        color = total > 0.001f ? color / total : LayerColors[0];
                        if (layers > (int)WorldLayer.Snow)
                        {
                            snow = data.Alphas[az, ax, (int)WorldLayer.Snow];
                        }
                    }
                    else
                    {
                        color = LayerColors[0];
                    }

                    // Forest canopy.
                    float f = SampleGrid(forest, forestN, (i + 0.5f) / n * forestN, (j + 0.5f) / n * forestN);
                    color = Color.Lerp(color, Color.Lerp(ForestColor, SnowForestColor, snow), Mathf.Clamp01(f) * 0.8f);

                    // Hill shading.
                    float hl = heights[j * n + Mathf.Max(0, i - 1)];
                    float hr = heights[j * n + Mathf.Min(n - 1, i + 1)];
                    float hd = heights[Mathf.Max(0, j - 1) * n + i];
                    float hu = heights[Mathf.Min(n - 1, j + 1) * n + i];
                    Vector3 normal = new Vector3(hl - hr, 2f * cell, hd - hu).normalized;
                    float shade = Mathf.Clamp(1f + (Vector3.Dot(normal, light) - light.y) * 1.5f, 0.55f, 1.3f);
                    color *= shade;

                    // Contour lines every 25 m, about one pixel wide whatever the slope.
                    float slope = new Vector2(hr - hl, hu - hd).magnitude * 0.5f;
                    if (slope > 0.01f)
                    {
                        float fraction = h / ContourStep;
                        float distance = Mathf.Abs(fraction - Mathf.Round(fraction)) * ContourStep / slope;
                        if (distance < 0.6f)
                        {
                            color *= 0.86f;
                        }
                    }

                    // Shore line of the sea.
                    if (h < sea + 0.6f)
                    {
                        color = Color.Lerp(color, ShallowSea, 0.35f);
                    }

                    // Rivers and lakes.
                    byte kind = WorldWater.KindAt(data, x, z);
                    if (kind != 0 && h < WorldWater.LevelAt(data, x, z) + 0.05f)
                    {
                        color = kind == 2 ? LakeColor : RiverColor;
                    }

                    // Roads and trails.
                    float edge = WorldRoads.EdgeDistance(data, x, z, out bool paved);
                    if (paved && edge < 1.2f)
                    {
                        color = edge < 0f ? PavedColor : PavedEdge;
                    }
                    else if (!paved && edge < 0f)
                    {
                        color = Color.Lerp(color, TrailColor, 0.85f);
                    }

                    color.a = 1f;
                    pixels[j * n + i] = color;
                }
            });

            return pixels;
        }

        private static float[] ForestDensity(WorldData data, int n)
        {
            float[] grid = new float[n * n];
            if (data.Trees == null)
            {
                return grid;
            }

            foreach (TreeInstance tree in data.Trees)
            {
                int x = Mathf.Clamp((int)(tree.position.x * n), 0, n - 1);
                int z = Mathf.Clamp((int)(tree.position.z * n), 0, n - 1);
                grid[z * n + x] += 1f;
            }

            // Two box blurs: individual trees become canopy.
            for (int pass = 0; pass < 2; pass++)
            {
                float[] blurred = new float[n * n];
                for (int z = 0; z < n; z++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float sum = 0f;
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int sx = Mathf.Clamp(x + dx, 0, n - 1);
                                int sz = Mathf.Clamp(z + dz, 0, n - 1);
                                sum += grid[sz * n + sx];
                            }
                        }

                        blurred[z * n + x] = sum / 9f;
                    }
                }

                grid = blurred;
            }

            // An 8 m cell with about one tree reads as forest.
            for (int i = 0; i < grid.Length; i++)
            {
                grid[i] = Smooth(0.15f, 0.9f, grid[i]);
            }

            return grid;
        }

        private static float SampleGrid(float[] grid, int n, float x, float z)
        {
            x = Mathf.Clamp(x - 0.5f, 0f, n - 1.001f);
            z = Mathf.Clamp(z - 0.5f, 0f, n - 1.001f);
            int x0 = (int)x;
            int z0 = (int)z;
            float tx = x - x0;
            float tz = z - z0;
            float a = Mathf.Lerp(grid[z0 * n + x0], grid[z0 * n + x0 + 1], tx);
            float b = Mathf.Lerp(grid[(z0 + 1) * n + x0], grid[(z0 + 1) * n + x0 + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        private static float Smooth(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
