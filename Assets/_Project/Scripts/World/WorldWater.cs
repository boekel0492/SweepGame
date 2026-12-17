using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    public sealed class WorldRiver
    {
        public readonly List<Vector3> Points = new List<Vector3>(); // y = water surface
        public readonly List<float> Widths = new List<float>();
        public readonly List<bool> InLake = new List<bool>();
        public bool Main;
    }

    public sealed class WorldLake
    {
        public float Level;
        public Vector2 Min;
        public Vector2 Max;
        public string Name;
    }

    /// <summary>
    /// Seeded rivers, streams and lakes. Water is routed over a coarse grid with a least-cost flow tree
    /// (low valleys are cheap, flowing uphill is expensive) so rivers wind through valleys to the sea.
    /// A few natural basins become lakes. Rivers carve their channel, banks and a valley into the heightmap,
    /// and fill a water-level grid that the rest of the generator uses to keep things out of the water.
    /// </summary>
    public sealed class WorldWater
    {
        public const float WaterCell = 4f;
        private const int Grid = 256;
        private const float StreamThreshold = 700f;
        private const float MainThreshold = 2600f;
        private const int MaxLakes = 3;
        private const float PointSpacing = 4f;

        private readonly WorldData data;
        private readonly int seed;
        private readonly float size;
        private readonly float half;
        private readonly float sea;
        private readonly WorldNoise routeNoise;
        private readonly float cell;

        private float[] coarse;
        private float[] filled;
        private int[] receiver;
        private List<int> order;
        private float[] accumulation;
        private int[] basinLabel;
        private readonly List<Basin> basins = new List<Basin>();
        private readonly HashSet<int> lakeBasins = new HashSet<int>();

        private sealed class Basin
        {
            public readonly List<int> Cells = new List<int>();
            public float Depth;
            public float Level;
        }

        public WorldWater(WorldData data, int seed)
        {
            this.data = data;
            this.seed = seed;
            size = data.Size;
            half = size * 0.5f;
            sea = data.SeaLevel;
            routeNoise = new WorldNoise(seed * 31 + 40);
            cell = size / Grid;
        }

        public void Generate()
        {
            data.Rivers = new List<WorldRiver>();
            data.Lakes = new List<WorldLake>();
            data.WaterGrid = Mathf.CeilToInt(size / WaterCell);
            data.WaterLevel = new float[data.WaterGrid * data.WaterGrid];
            data.WaterKind = new byte[data.WaterGrid * data.WaterGrid];
            for (int i = 0; i < data.WaterLevel.Length; i++)
            {
                data.WaterLevel[i] = float.MinValue;
            }

            SampleCoarse();
            Flood();
            FindBasins();
            Route();
            Accumulate();
            TraceRivers();
            FillLakes();
            BuildShore();
        }

        // Water level spread a few cells onto the banks, for mud/sand painting, reeds and keeping trees back.
        private void BuildShore()
        {
            int n = data.WaterGrid;
            float[] shore = (float[])data.WaterLevel.Clone();
            float[] next = new float[shore.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                System.Array.Copy(shore, next, shore.Length);
                for (int z = 1; z < n - 1; z++)
                {
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = z * n + x;
                        if (shore[i] > float.MinValue)
                        {
                            continue;
                        }

                        float best = Mathf.Max(Mathf.Max(shore[i - 1], shore[i + 1]), Mathf.Max(shore[i - n], shore[i + n]));
                        next[i] = best;
                    }
                }

                System.Array.Copy(next, shore, shore.Length);
            }

            data.ShoreLevel = shore;
        }

        /// <summary>Level of the nearest river or lake within ~12 m, or float.MinValue.</summary>
        public static float ShoreAt(WorldData world, float x, float z)
        {
            if (world.ShoreLevel == null)
            {
                return float.MinValue;
            }

            int n = world.WaterGrid;
            int ix = Mathf.FloorToInt((x + world.Size * 0.5f) / WaterCell);
            int iz = Mathf.FloorToInt((z + world.Size * 0.5f) / WaterCell);
            return ix < 0 || iz < 0 || ix >= n || iz >= n ? float.MinValue : world.ShoreLevel[iz * n + ix];
        }

        /// <summary>
        /// 0..1 "river bank / lake shore" weight for texturing: bilinear over the water grid so the bank
        /// edge doesn't show the 4 m cells.
        /// </summary>
        public static float BankWeight(WorldData world, float x, float z, float height, float jitter)
        {
            if (world.ShoreLevel == null)
            {
                return 0f;
            }

            int n = world.WaterGrid;
            float fx = (x + world.Size * 0.5f) / WaterCell - 0.5f;
            float fz = (z + world.Size * 0.5f) / WaterCell - 0.5f;
            int ix = Mathf.FloorToInt(fx);
            int iz = Mathf.FloorToInt(fz);
            float tx = fx - ix;
            float tz = fz - iz;
            float result = 0f;
            for (int dz = 0; dz <= 1; dz++)
            {
                for (int dx = 0; dx <= 1; dx++)
                {
                    int cx = ix + dx;
                    int cz = iz + dz;
                    if (cx < 0 || cz < 0 || cx >= n || cz >= n)
                    {
                        continue;
                    }

                    float level = world.ShoreLevel[cz * n + cx];
                    if (level <= float.MinValue)
                    {
                        continue;
                    }

                    float above = height - level + jitter;
                    float bank = 1f - Mathf.Clamp01((above - 0.3f) / 1.0f);
                    bank = bank * bank * (3f - 2f * bank);
                    result += bank * (dx == 1 ? tx : 1f - tx) * (dz == 1 ? tz : 1f - tz);
                }
            }

            return result;
        }

        // ---------------------------------------------------------------- queries
        public static float LevelAt(WorldData world, float x, float z)
        {
            if (world.WaterLevel == null)
            {
                return float.MinValue;
            }

            int n = world.WaterGrid;
            int ix = Mathf.FloorToInt((x + world.Size * 0.5f) / WaterCell);
            int iz = Mathf.FloorToInt((z + world.Size * 0.5f) / WaterCell);
            if (ix < 0 || iz < 0 || ix >= n || iz >= n)
            {
                return float.MinValue;
            }

            return world.WaterLevel[iz * n + ix];
        }

        /// <summary>0 = dry, 1 = river or stream, 2 = lake.</summary>
        public static byte KindAt(WorldData world, float x, float z)
        {
            if (world.WaterKind == null)
            {
                return 0;
            }

            int n = world.WaterGrid;
            int ix = Mathf.FloorToInt((x + world.Size * 0.5f) / WaterCell);
            int iz = Mathf.FloorToInt((z + world.Size * 0.5f) / WaterCell);
            return ix < 0 || iz < 0 || ix >= n || iz >= n ? (byte)0 : world.WaterKind[iz * n + ix];
        }

        /// <summary>True when the point is in (or within margin metres above) a river or lake.</summary>
        public static bool InWater(WorldData world, float x, float z, float margin = 0f)
        {
            float level = LevelAt(world, x, z);
            return level > float.MinValue && WorldGenerator.SampleHeight(world, x, z) < level + margin;
        }

        // ---------------------------------------------------------------- coarse grid
        private void SampleCoarse()
        {
            coarse = new float[Grid * Grid];
            for (int z = 0; z < Grid; z++)
            {
                for (int x = 0; x < Grid; x++)
                {
                    float wx = (x + 0.5f) * cell - half;
                    float wz = (z + 0.5f) * cell - half;
                    float sum = 0f;
                    for (int s = 0; s < 4; s++)
                    {
                        sum += WorldGenerator.SampleHeight(data, wx + ((s & 1) - 0.5f) * cell * 0.5f, wz + ((s >> 1) - 0.5f) * cell * 0.5f);
                    }

                    coarse[z * Grid + x] = sum * 0.25f;
                }
            }
        }

        private bool IsOutlet(int i)
        {
            int x = i % Grid;
            int z = i / Grid;
            return coarse[i] < sea || x == 0 || z == 0 || x == Grid - 1 || z == Grid - 1;
        }

        // Priority flood: finds how deep every depression is and at what level it spills.
        private void Flood()
        {
            filled = (float[])coarse.Clone();
            bool[] done = new bool[Grid * Grid];
            MinHeap heap = new MinHeap(Grid * Grid);
            for (int i = 0; i < coarse.Length; i++)
            {
                if (IsOutlet(i))
                {
                    done[i] = true;
                    heap.Push(i, coarse[i]);
                }
            }

            while (heap.Count > 0)
            {
                int i = heap.Pop(out float level);
                int x = i % Grid;
                int z = i / Grid;
                for (int n = 0; n < 8; n++)
                {
                    int nx = x + Dx[n];
                    int nz = z + Dz[n];
                    if (nx < 0 || nz < 0 || nx >= Grid || nz >= Grid)
                    {
                        continue;
                    }

                    int j = nz * Grid + nx;
                    if (done[j])
                    {
                        continue;
                    }

                    done[j] = true;
                    filled[j] = Mathf.Max(coarse[j], level + 0.001f);
                    heap.Push(j, filled[j]);
                }
            }
        }

        private void FindBasins()
        {
            basinLabel = new int[Grid * Grid];
            for (int i = 0; i < basinLabel.Length; i++)
            {
                basinLabel[i] = -1;
            }

            Stack<int> stack = new Stack<int>();
            for (int start = 0; start < coarse.Length; start++)
            {
                if (basinLabel[start] >= 0 || !InBasin(start))
                {
                    continue;
                }

                Basin basin = new Basin { Level = filled[start] };
                basinLabel[start] = basins.Count;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    basin.Cells.Add(i);
                    basin.Depth = Mathf.Max(basin.Depth, filled[i] - coarse[i]);
                    int x = i % Grid;
                    int z = i / Grid;
                    for (int n = 0; n < 4; n++)
                    {
                        int nx = x + Dx[n];
                        int nz = z + Dz[n];
                        if (nx < 0 || nz < 0 || nx >= Grid || nz >= Grid)
                        {
                            continue;
                        }

                        int j = nz * Grid + nx;
                        if (basinLabel[j] < 0 && InBasin(j))
                        {
                            basinLabel[j] = basins.Count;
                            stack.Push(j);
                        }
                    }
                }

                basins.Add(basin);
            }

            // Keep a few medium, properly deep basins as lakes; rivers cut through the rest.
            List<int> candidates = new List<int>();
            for (int b = 0; b < basins.Count; b++)
            {
                if (basins[b].Cells.Count >= 60 && basins[b].Cells.Count <= 1800 && basins[b].Depth > 2f)
                {
                    candidates.Add(b);
                }
            }

            candidates.Sort((a, b) => basins[b].Depth.CompareTo(basins[a].Depth));
            for (int i = 0; i < candidates.Count && lakeBasins.Count < MaxLakes; i++)
            {
                lakeBasins.Add(candidates[i]);
            }
        }

        private bool InBasin(int i)
        {
            return filled[i] - coarse[i] > 0.5f && coarse[i] > sea;
        }

        private bool IsLakeCell(int i)
        {
            return basinLabel[i] >= 0 && lakeBasins.Contains(basinLabel[i]);
        }

        // Least-cost flow tree grown from the sea: every land cell drains to its receiver.
        private void Route()
        {
            float[] cost = new float[Grid * Grid];
            receiver = new int[Grid * Grid];
            bool[] done = new bool[Grid * Grid];
            float[] roughness = new float[Grid * Grid];
            for (int i = 0; i < cost.Length; i++)
            {
                cost[i] = float.MaxValue;
                receiver[i] = -1;
                float wx = (i % Grid + 0.5f) * cell - half;
                float wz = (i / Grid + 0.5f) * cell - half;
                roughness[i] = 0.5f + routeNoise.Fbm(wx / 260f, wz / 260f, 4) * 1.2f + (routeNoise.Fbm(wx / 70f + 5f, wz / 70f, 2) - 0.5f) * 0.4f;
            }

            MinHeap heap = new MinHeap(Grid * Grid * 4);
            for (int i = 0; i < coarse.Length; i++)
            {
                if (IsOutlet(i))
                {
                    cost[i] = 0f;
                    heap.Push(i, 0f);
                }
            }

            order = new List<int>(Grid * Grid);
            while (heap.Count > 0)
            {
                int i = heap.Pop(out float current);
                if (done[i])
                {
                    continue;
                }

                done[i] = true;
                order.Add(i);
                int x = i % Grid;
                int z = i / Grid;
                for (int n = 0; n < 8; n++)
                {
                    int nx = x + Dx[n];
                    int nz = z + Dz[n];
                    if (nx < 0 || nz < 0 || nx >= Grid || nz >= Grid)
                    {
                        continue;
                    }

                    int j = nz * Grid + nx;
                    if (done[j])
                    {
                        continue;
                    }

                    float length = n < 4 ? 1f : 1.414f;
                    float lowland = 0.15f + Mathf.Max(coarse[j] - sea, 0f) / 40f;
                    float uphill = Mathf.Max(0f, coarse[i] - coarse[j]) * 12f;
                    float next = current + length * roughness[j] * lowland + uphill;
                    if (next < cost[j])
                    {
                        cost[j] = next;
                        receiver[j] = i;
                        heap.Push(j, next);
                    }
                }
            }
        }

        private void Accumulate()
        {
            accumulation = new float[Grid * Grid];
            for (int i = 0; i < accumulation.Length; i++)
            {
                accumulation[i] = coarse[i] > sea ? 1f : 0f;
            }

            for (int k = order.Count - 1; k >= 0; k--)
            {
                int i = order[k];
                int r = receiver[i];
                if (r >= 0)
                {
                    accumulation[r] += accumulation[i];
                }
            }
        }

        // ---------------------------------------------------------------- rivers
        private void TraceRivers()
        {
            int[] upstream = new int[Grid * Grid];
            List<int> sources = new List<int>();
            for (int i = 0; i < coarse.Length; i++)
            {
                if (IsRiverCell(i) && receiver[i] >= 0)
                {
                    upstream[receiver[i]]++;
                }
            }

            for (int i = 0; i < coarse.Length; i++)
            {
                if (IsRiverCell(i) && upstream[i] == 0)
                {
                    sources.Add(i);
                }
            }

            // Biggest catchments first, so main rivers are traced whole and tributaries join them.
            sources.Sort((a, b) => accumulation[b].CompareTo(accumulation[a]));
            bool[] taken = new bool[Grid * Grid];
            int index = 0;
            foreach (int source in sources)
            {
                List<int> path = new List<int>();
                int i = source;
                while (i >= 0)
                {
                    path.Add(i);
                    if (taken[i] || coarse[i] < sea - 1f)
                    {
                        break;
                    }

                    taken[i] = true;
                    i = receiver[i];
                }

                if (path.Count > 6)
                {
                    BuildRiver(path, index++);
                }
            }
        }

        private bool IsRiverCell(int i)
        {
            return accumulation[i] >= StreamThreshold && coarse[i] > sea;
        }

        private void BuildRiver(List<int> path, int index)
        {
            List<Vector2> points = new List<Vector2>(path.Count);
            List<float> flow = new List<float>(path.Count);
            foreach (int i in path)
            {
                points.Add(new Vector2((i % Grid + 0.5f) * cell - half, (i / Grid + 0.5f) * cell - half));
                flow.Add(accumulation[i]);
            }

            // The route comes from an 8-direction grid; resample and relax it so bends become sweeping curves.
            List<float> flowCopy = flow;
            points = Resample(points, 8f);
            flow = new List<float>(points.Count);
            for (int j = 0; j < points.Count; j++)
            {
                flow.Add(flowCopy[Mathf.Min(flowCopy.Count - 1, j * flowCopy.Count / Mathf.Max(1, points.Count))]);
            }

            Relax(points, 5, 4);
            points = Chaikin(points, 2);
            flow = Stretch(flow, points.Count);
            Meander(points, flow, index);
            points = Chaikin(points, 2);
            points = Resample(points, PointSpacing);
            if (points.Count < 8)
            {
                return;
            }

            int count = points.Count;
            float[] terrain = new float[count];
            for (int j = 0; j < count; j++)
            {
                terrain[j] = WorldGenerator.SampleHeight(data, points[j].x, points[j].y);
            }

            WorldRiver river = new WorldRiver { Main = flow[flow.Count - 1] >= MainThreshold };
            float level = float.MaxValue;
            for (int j = 0; j < count; j++)
            {
                float a = flow[Mathf.Min(flow.Count - 1, j * flow.Count / count)];
                float width = Mathf.Clamp(3f + 19f * Mathf.Sqrt(Mathf.Max(a - StreamThreshold, 0f) / 6000f), 3f, 24f);
                float smooth = 0f;
                int samples = 0;
                for (int k = Mathf.Max(0, j - 4); k <= Mathf.Min(count - 1, j + 4); k++)
                {
                    smooth += terrain[k];
                    samples++;
                }

                smooth /= samples;
                int coarseIndex = CoarseIndex(points[j]);
                bool inLake = coarseIndex >= 0 && IsLakeCell(coarseIndex);
                if (inLake)
                {
                    level = Mathf.Min(level, basins[basinLabel[coarseIndex]].Level - 0.4f);
                }
                else
                {
                    level = Mathf.Min(level, Mathf.Max(smooth - 1.2f - width * 0.05f, sea));
                }

                river.Points.Add(new Vector3(points[j].x, level, points[j].y));
                river.Widths.Add(width);
                river.InLake.Add(inLake);
            }

            Carve(river);
            data.Rivers.Add(river);
        }

        private int CoarseIndex(Vector2 p)
        {
            int x = Mathf.FloorToInt((p.x + half) / cell);
            int z = Mathf.FloorToInt((p.y + half) / cell);
            return x < 0 || z < 0 || x >= Grid || z >= Grid ? -1 : z * Grid + x;
        }

        private void Meander(List<Vector2> points, List<float> flow, int index)
        {
            int count = points.Count;
            Vector2[] offset = new Vector2[count];
            float distance = 0f;
            for (int j = 0; j < count; j++)
            {
                if (j > 0)
                {
                    distance += Vector2.Distance(points[j], points[j - 1]);
                }

                Vector2 tangent = (points[Mathf.Min(count - 1, j + 1)] - points[Mathf.Max(0, j - 1)]).normalized;
                Vector2 normal = new Vector2(-tangent.y, tangent.x);
                float a = flow[Mathf.Min(flow.Count - 1, j * flow.Count / count)];
                float amplitude = Mathf.Clamp(6f + Mathf.Sqrt(a) * 0.25f, 6f, 30f);
                float wave = (routeNoise.Perlin(distance / 170f, 3.3f + index) - 0.5f) * 2f * amplitude
                    + (routeNoise.Perlin(distance / 55f, 7.1f + index) - 0.5f) * amplitude * 0.5f;
                float fade = Mathf.Min(1f, Mathf.Min(j, count - 1 - j) / 4f);
                offset[j] = normal * wave * fade;
            }

            for (int j = 0; j < count; j++)
            {
                points[j] += offset[j];
            }
        }

        // Channel (parabolic bed), banks and a valley whose sides ease from gentle to ~15 degrees.
        private void Carve(WorldRiver river)
        {
            float[,] heights = data.Heights;
            int resolution = data.HeightResolution;
            float step = size / (resolution - 1);
            float max = data.MaxHeight;
            int waterGrid = data.WaterGrid;
            for (int j = 0; j < river.Points.Count; j++)
            {
                if (river.InLake[j])
                {
                    continue;
                }

                Vector3 p = river.Points[j];
                float width = river.Widths[j];
                // The heightmap has ~2 m between samples, so carve a little wider than the water itself and
                // keep the channel edge below the surface; otherwise narrow streams vanish under the terrain.
                float halfWidth = width * 0.5f + 1.5f;
                float depth = 0.7f + width * 0.06f;
                float radius = Mathf.Min(90f, halfWidth + 60f);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((p.x - radius + half) / step));
                int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((p.x + radius + half) / step));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((p.z - radius + half) / step));
                int z1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((p.z + radius + half) / step));
                for (int z = z0; z <= z1; z++)
                {
                    float dz = z * step - half - p.z;
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x * step - half - p.x;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d > radius)
                        {
                            continue;
                        }

                        float profile;
                        if (d < halfWidth)
                        {
                            float t = d / halfWidth;
                            profile = p.y - 0.35f - depth * (1f - t * t);
                        }
                        else
                        {
                            float out_ = d - halfWidth;
                            float bank = Mathf.Min(out_, 2.5f) * 0.5f;
                            profile = p.y - 0.35f + bank + out_ * (0.12f + 0.25f * SmoothStep(4f, 30f, out_));
                        }

                        float h = profile / max;
                        if (h < heights[z, x])
                        {
                            heights[z, x] = Mathf.Max(0f, h);
                        }
                    }
                }

                // Water surface for the water grid (used to keep trees, grass and props out of rivers).
                float wetRadius = halfWidth + 2f;
                int wx0 = Mathf.Max(0, Mathf.FloorToInt((p.x - wetRadius + half) / WaterCell));
                int wx1 = Mathf.Min(waterGrid - 1, Mathf.FloorToInt((p.x + wetRadius + half) / WaterCell));
                int wz0 = Mathf.Max(0, Mathf.FloorToInt((p.z - wetRadius + half) / WaterCell));
                int wz1 = Mathf.Min(waterGrid - 1, Mathf.FloorToInt((p.z + wetRadius + half) / WaterCell));
                for (int z = wz0; z <= wz1; z++)
                {
                    for (int x = wx0; x <= wx1; x++)
                    {
                        float cx = (x + 0.5f) * WaterCell - half - p.x;
                        float cz = (z + 0.5f) * WaterCell - half - p.z;
                        if (cx * cx + cz * cz <= wetRadius * wetRadius)
                        {
                            int w = z * waterGrid + x;
                            data.WaterLevel[w] = Mathf.Max(data.WaterLevel[w], p.y);
                            if (data.WaterKind[w] == 0)
                            {
                                data.WaterKind[w] = 1;
                            }
                        }
                    }
                }
            }
        }

        // ---------------------------------------------------------------- lakes
        private static readonly string[] LakeNames = { "Mirror Lake", "Coldwater Lake", "Reed Lake", "Stillwater", "Blackpond" };

        private void FillLakes()
        {
            int waterGrid = data.WaterGrid;
            int lakeIndex = 0;
            foreach (int b in lakeBasins)
            {
                Basin basin = basins[b];
                float level = basin.Level - 0.4f;
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
                Vector2 max = new Vector2(float.MinValue, float.MinValue);
                foreach (int i in basin.Cells)
                {
                    // Dilate by one coarse cell so the shoreline is decided by the real terrain.
                    int cx = i % Grid;
                    int cz = i / Grid;
                    float x0 = (cx - 1) * cell - half;
                    float z0 = (cz - 1) * cell - half;
                    for (float z = z0; z < z0 + cell * 3f; z += WaterCell)
                    {
                        for (float x = x0; x < x0 + cell * 3f; x += WaterCell)
                        {
                            int gx = Mathf.FloorToInt((x + half) / WaterCell);
                            int gz = Mathf.FloorToInt((z + half) / WaterCell);
                            if (gx < 0 || gz < 0 || gx >= waterGrid || gz >= waterGrid)
                            {
                                continue;
                            }

                            float wx = (gx + 0.5f) * WaterCell - half;
                            float wz = (gz + 0.5f) * WaterCell - half;
                            if (WorldGenerator.SampleHeight(data, wx, wz) < level + 0.6f)
                            {
                                int w = gz * waterGrid + gx;
                                data.WaterLevel[w] = Mathf.Max(data.WaterLevel[w], level);
                                data.WaterKind[w] = 2;
                                min = Vector2.Min(min, new Vector2(wx, wz));
                                max = Vector2.Max(max, new Vector2(wx, wz));
                            }
                        }
                    }
                }

                data.Lakes.Add(new WorldLake { Level = level, Min = min, Max = max, Name = LakeNames[lakeIndex++ % LakeNames.Length] });
            }
        }

        // ---------------------------------------------------------------- helpers
        private static readonly int[] Dx = { -1, 1, 0, 0, -1, 1, -1, 1 };
        private static readonly int[] Dz = { 0, 0, -1, 1, -1, 1, 1, -1 };

        // Moving average over +-radius points, endpoints fixed.
        private static void Relax(List<Vector2> points, int radius, int passes)
        {
            Vector2[] copy = new Vector2[points.Count];
            for (int pass = 0; pass < passes; pass++)
            {
                points.CopyTo(copy);
                for (int i = 1; i < points.Count - 1; i++)
                {
                    int r = Mathf.Min(radius, Mathf.Min(i, points.Count - 1 - i));
                    Vector2 sum = Vector2.zero;
                    for (int k = i - r; k <= i + r; k++)
                    {
                        sum += copy[k];
                    }

                    points[i] = sum / (2 * r + 1);
                }
            }
        }

        private static List<float> Stretch(List<float> values, int count)
        {
            List<float> result = new List<float>(count);
            for (int j = 0; j < count; j++)
            {
                result.Add(values[Mathf.Min(values.Count - 1, j * values.Count / Mathf.Max(1, count))]);
            }

            return result;
        }

        private static List<Vector2> Chaikin(List<Vector2> points, int iterations)
        {
            for (int it = 0; it < iterations; it++)
            {
                List<Vector2> next = new List<Vector2>(points.Count * 2) { points[0] };
                for (int i = 0; i < points.Count - 1; i++)
                {
                    next.Add(Vector2.Lerp(points[i], points[i + 1], 0.25f));
                    next.Add(Vector2.Lerp(points[i], points[i + 1], 0.75f));
                }

                next.Add(points[points.Count - 1]);
                points = next;
            }

            return points;
        }

        private static List<Vector2> Resample(List<Vector2> points, float spacing)
        {
            List<Vector2> result = new List<Vector2> { points[0] };
            float carry = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                float length = Vector2.Distance(a, b);
                float t = spacing - carry;
                while (t <= length)
                {
                    result.Add(Vector2.Lerp(a, b, t / length));
                    t += spacing;
                }

                carry = length - (t - spacing);
            }

            return result;
        }

        private static float SmoothStep(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private sealed class MinHeap
        {
            private int[] items;
            private float[] keys;

            public MinHeap(int capacity)
            {
                items = new int[capacity];
                keys = new float[capacity];
            }

            public int Count { get; private set; }

            public void Push(int item, float key)
            {
                if (Count == items.Length)
                {
                    System.Array.Resize(ref items, items.Length * 2);
                    System.Array.Resize(ref keys, keys.Length * 2);
                }

                int i = Count++;
                while (i > 0)
                {
                    int parent = (i - 1) >> 1;
                    if (keys[parent] <= key)
                    {
                        break;
                    }

                    items[i] = items[parent];
                    keys[i] = keys[parent];
                    i = parent;
                }

                items[i] = item;
                keys[i] = key;
            }

            public int Pop(out float key)
            {
                int top = items[0];
                key = keys[0];
                Count--;
                int last = items[Count];
                float lastKey = keys[Count];
                int i = 0;
                while (true)
                {
                    int child = i * 2 + 1;
                    if (child >= Count)
                    {
                        break;
                    }

                    if (child + 1 < Count && keys[child + 1] < keys[child])
                    {
                        child++;
                    }

                    if (keys[child] >= lastKey)
                    {
                        break;
                    }

                    items[i] = items[child];
                    keys[i] = keys[child];
                    i = child;
                }

                items[i] = last;
                keys[i] = lastKey;
                return top;
            }
        }
    }
}
