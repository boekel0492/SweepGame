using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    public sealed class WorldRoad
    {
        public readonly List<Vector3> Points = new List<Vector3>();
        public readonly List<Vector2Int> Bridges = new List<Vector2Int>(); // point index ranges carried by a bridge
        public float Width;
        public bool Paved;

        public bool OnBridge(int index)
        {
            foreach (Vector2Int span in Bridges)
            {
                if (index >= span.x && index <= span.y)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Seeded road network: a few junctions on flat land, joined by paved roads that follow the terrain
    /// (A* over a coarse grid), plus dirt trails into the forest. Roads flatten the heightmap and fill a
    /// distance grid that painting, trees, rocks and grass use to stay off the road.
    /// </summary>
    public sealed class WorldRoads
    {
        private const float PathCell = 10f;
        private const float EdgeCell = 2f;
        private const float PointSpacing = 4f;
        public const float PavedWidth = 8f;
        public const float TrailWidth = 3.6f;

        private readonly WorldData data;
        private readonly int seed;
        private readonly float size;
        private readonly float half;
        private readonly float sea;
        private readonly System.Func<float, float, float> forestMask;

        private int cells;
        private float[] cellHeight;
        private bool[] blocked;
        private bool[] used;
        private byte[] wet; // 1 = river (bridgeable), 2 = lake

        public WorldRoads(WorldData data, int seed, System.Func<float, float, float> forestMask)
        {
            this.data = data;
            this.seed = seed;
            size = data.Size;
            half = size * 0.5f;
            sea = data.SeaLevel;
            this.forestMask = forestMask;
        }

        public void Generate()
        {
            data.Roads = new List<WorldRoad>();
            BuildCostGrid();
            List<Vector2> nodes = PickJunctions();
            if (nodes.Count >= 2)
            {
                foreach (Vector2Int edge in Connect(nodes))
                {
                    AddRoad(nodes[edge.x], nodes[edge.y], PavedWidth, true);
                }

                AddTrails(nodes);
            }

            Flatten();
            BuildEdgeGrid();
        }

        public static float EdgeDistance(WorldData world, float x, float z, out bool paved)
        {
            paved = false;
            if (world.RoadEdge == null)
            {
                return 1000f;
            }

            int n = world.RoadGrid;
            int ix = (int)((x + world.Size * 0.5f) / EdgeCell);
            int iz = (int)((z + world.Size * 0.5f) / EdgeCell);
            if (ix < 0 || iz < 0 || ix >= n || iz >= n)
            {
                return 1000f;
            }

            int index = iz * n + ix;
            paved = world.RoadKind[index] == 1;
            return world.RoadEdge[index];
        }

        public static float EdgeDistance(WorldData world, float x, float z)
        {
            return EdgeDistance(world, x, z, out _);
        }

        private float Height(float x, float z)
        {
            return WorldGenerator.SampleHeight(data, x, z);
        }

        private void BuildCostGrid()
        {
            cells = Mathf.FloorToInt(size / PathCell);
            cellHeight = new float[cells * cells];
            blocked = new bool[cells * cells];
            used = new bool[cells * cells];
            wet = new byte[cells * cells];
            for (int z = 0; z < cells; z++)
            {
                for (int x = 0; x < cells; x++)
                {
                    float h = Height(CellX(x), CellX(z));
                    int i = z * cells + x;
                    cellHeight[i] = h;
                    byte water = 0;
                    for (int s = 0; s < 4 && water == 0; s++)
                    {
                        float px = CellX(x) + ((s & 1) - 0.5f) * PathCell * 0.6f;
                        float pz = CellX(z) + ((s >> 1) - 0.5f) * PathCell * 0.6f;
                        if (WorldWater.InWater(data, px, pz, 0.4f))
                        {
                            water = WorldWater.KindAt(data, px, pz);
                        }
                    }

                    wet[i] = water;
                    if (water != 0)
                    {
                        // Over a river the road runs on a bridge; use the bank height, not the river bed.
                        cellHeight[i] = Mathf.Max(h, WorldWater.LevelAt(data, CellX(x), CellX(z)) + 1.5f);
                    }

                    blocked[i] = h - sea < 3f && water == 0 || water == 2 || x == 0 || z == 0 || x == cells - 1 || z == cells - 1;
                }
            }
        }

        private float CellX(int i)
        {
            return (i + 0.5f) * PathCell - half;
        }

        private int ToCell(float v)
        {
            return Mathf.Clamp(Mathf.FloorToInt((v + half) / PathCell), 0, cells - 1);
        }

        private List<Vector2> PickJunctions()
        {
            List<Vector2> nodes = new List<Vector2>();
            // Grotere kaart = meer kruispunten (4x4 bij 4 km, 5x5 bij 6 km).
            int sectors = Mathf.Clamp(Mathf.RoundToInt(size / 1200f), 4, 6);
            float sector = size / sectors;
            for (int sz = 0; sz < sectors; sz++)
            {
                for (int sx = 0; sx < sectors; sx++)
                {
                    float bestScore = float.MaxValue;
                    Vector2 best = Vector2.zero;
                    Vector2 centre = new Vector2((sx + 0.5f) * sector - half, (sz + 0.5f) * sector - half);
                    for (int j = 0; j < 14; j++)
                    {
                        for (int i = 0; i < 14; i++)
                        {
                            float x = sx * sector - half + (i + 0.2f + WorldNoise.Hash01(i + sx * 31, j + sz * 31, seed + 71) * 0.6f) * sector / 14f;
                            float z = sz * sector - half + (j + 0.2f + WorldNoise.Hash01(i + sx * 31, j + sz * 31, seed + 72) * 0.6f) * sector / 14f;
                            float above = Height(x, z) - sea;
                            if (above < 7f || above > 110f || blocked[ToCell(z) * cells + ToCell(x)])
                            {
                                continue;
                            }

                            float slope = WorldGenerator.SampleSlope(data, x, z);
                            if (slope > 14f)
                            {
                                continue;
                            }

                            float score = slope + Mathf.Abs(above - 30f) * 0.12f + Vector2.Distance(centre, new Vector2(x, z)) * 0.012f;
                            if (score < bestScore)
                            {
                                bestScore = score;
                                best = new Vector2(x, z);
                            }
                        }
                    }

                    if (bestScore < float.MaxValue)
                    {
                        nodes.Add(best);
                    }
                }
            }

            return nodes;
        }

        private static List<Vector2Int> Connect(List<Vector2> nodes)
        {
            // Minimum spanning tree plus the two shortest extra links, so the network has a loop or two.
            List<Vector2Int> edges = new List<Vector2Int>();
            bool[] inTree = new bool[nodes.Count];
            inTree[0] = true;
            for (int added = 1; added < nodes.Count; added++)
            {
                float best = float.MaxValue;
                Vector2Int pick = Vector2Int.zero;
                for (int a = 0; a < nodes.Count; a++)
                {
                    if (!inTree[a])
                    {
                        continue;
                    }

                    for (int b = 0; b < nodes.Count; b++)
                    {
                        if (inTree[b])
                        {
                            continue;
                        }

                        float d = Vector2.Distance(nodes[a], nodes[b]);
                        if (d < best)
                        {
                            best = d;
                            pick = new Vector2Int(a, b);
                        }
                    }
                }

                inTree[pick.y] = true;
                edges.Add(pick);
            }

            List<Vector2Int> extra = new List<Vector2Int>();
            for (int a = 0; a < nodes.Count; a++)
            {
                for (int b = a + 1; b < nodes.Count; b++)
                {
                    bool exists = false;
                    foreach (Vector2Int e in edges)
                    {
                        if ((e.x == a && e.y == b) || (e.x == b && e.y == a))
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists && Vector2.Distance(nodes[a], nodes[b]) < 1500f)
                    {
                        extra.Add(new Vector2Int(a, b));
                    }
                }
            }

            extra.Sort((p, q) => Vector2.Distance(nodes[p.x], nodes[p.y]).CompareTo(Vector2.Distance(nodes[q.x], nodes[q.y])));
            for (int i = 0; i < extra.Count && i < 4; i++)
            {
                edges.Add(extra[i]);
            }

            return edges;
        }

        private void AddTrails(List<Vector2> nodes)
        {
            int made = 0;
            for (int attempt = 0; attempt < 80 && made < 9; attempt++)
            {
                Vector2 from = nodes[Mathf.FloorToInt(WorldNoise.Hash01(attempt, 3, seed + 81) * nodes.Count) % nodes.Count];
                float angle = WorldNoise.Hash01(attempt, 4, seed + 82) * Mathf.PI * 2f;
                float distance = 300f + WorldNoise.Hash01(attempt, 5, seed + 83) * 450f;
                Vector2 to = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                if (Mathf.Abs(to.x) > half - 60f || Mathf.Abs(to.y) > half - 60f)
                {
                    continue;
                }

                float above = Height(to.x, to.y) - sea;
                if (above < 8f || above > 150f || forestMask(to.x, to.y) < 0.4f)
                {
                    continue;
                }

                if (AddRoad(from, to, TrailWidth, false))
                {
                    made++;
                }
            }
        }

        private bool AddRoad(Vector2 from, Vector2 to, float width, bool paved)
        {
            List<int> path = FindPath(ToCell(from.x) + ToCell(from.y) * cells, ToCell(to.x) + ToCell(to.y) * cells, paved);
            if (path == null || path.Count < 3)
            {
                return false;
            }

            List<Vector2> line = new List<Vector2>(path.Count);
            foreach (int cell in path)
            {
                line.Add(new Vector2(CellX(cell % cells), CellX(cell / cells)));
                used[cell] = true;
            }

            for (int i = 0; i < 3; i++)
            {
                line = Chaikin(line);
            }

            line = Resample(line, PointSpacing);
            float[] heights = new float[line.Count];
            bool[] overWater = new bool[line.Count];
            for (int i = 0; i < line.Count; i++)
            {
                heights[i] = Height(line[i].x, line[i].y);
                overWater[i] = WorldWater.InWater(data, line[i].x, line[i].y, 0.6f);
            }

            List<Vector2Int> spans = FindSpans(overWater);
            foreach (Vector2Int span in spans)
            {
                // Before smoothing, bridge the gap between the banks so the road doesn't dip into the valley.
                float left = heights[span.x];
                float right = heights[span.y];
                float deck = Mathf.Max(left, right);
                for (int i = span.x; i <= span.y; i++)
                {
                    heights[i] = deck;
                }
            }

            float[] temp = new float[heights.Length];
            for (int pass = 0; pass < 36; pass++)
            {
                for (int i = 0; i < heights.Length; i++)
                {
                    float a = heights[Mathf.Max(0, i - 1)];
                    float b = heights[Mathf.Min(heights.Length - 1, i + 1)];
                    temp[i] = heights[i] * 0.5f + (a + b) * 0.25f;
                }

                System.Array.Copy(temp, heights, heights.Length);
            }

            WorldRoad road = new WorldRoad { Width = width, Paved = paved };
            foreach (Vector2Int span in spans)
            {
                float water = float.MinValue;
                for (int i = span.x; i <= span.y; i++)
                {
                    water = Mathf.Max(water, WorldWater.LevelAt(data, line[i].x, line[i].y));
                }

                float clearance = paved ? 2.6f : 1.4f;
                for (int i = span.x; i <= span.y; i++)
                {
                    heights[i] = Mathf.Max(heights[i], water + clearance);
                }

                road.Bridges.Add(span);
            }

            for (int i = 0; i < line.Count; i++)
            {
                road.Points.Add(new Vector3(line[i].x, Mathf.Max(heights[i], sea + 2f), line[i].y));
            }

            data.Roads.Add(road);
            return true;
        }

        private List<int> FindPath(int start, int goal, bool paved)
        {
            int total = cells * cells;
            float[] g = new float[total];
            int[] came = new int[total];
            bool[] closed = new bool[total];
            for (int i = 0; i < total; i++)
            {
                g[i] = float.MaxValue;
                came[i] = -1;
            }

            if (blocked[start] || blocked[goal])
            {
                return null;
            }

            MinHeap open = new MinHeap(4096);
            g[start] = 0f;
            int gx = goal % cells;
            int gz = goal / cells;
            open.Push(start, 0f);
            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
            float steepLimit = paved ? 0.12f : 0.2f;
            while (open.Count > 0)
            {
                int current = open.Pop();
                if (current == goal)
                {
                    break;
                }

                if (closed[current])
                {
                    continue;
                }

                closed[current] = true;
                int cx = current % cells;
                int cz = current / cells;
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + dx[k];
                    int nz = cz + dz[k];
                    if (nx < 0 || nz < 0 || nx >= cells || nz >= cells)
                    {
                        continue;
                    }

                    int next = nz * cells + nx;
                    if (closed[next] || blocked[next])
                    {
                        continue;
                    }

                    float length = k < 4 ? PathCell : PathCell * 1.41421f;
                    float grade = Mathf.Abs(cellHeight[next] - cellHeight[current]) / length;
                    float cost = length * (1f + 30f * grade * grade + (grade > steepLimit ? 25f : 0f));
                    if (cellHeight[next] - sea < 6f)
                    {
                        cost += length * 0.6f;
                    }

                    if (wet[next] == 1)
                    {
                        // Bridges are expensive: cross rivers rarely, and straight across.
                        cost += length * (paved ? 14f : 8f);
                        if (came[current] >= 0 && wet[current] == 1)
                        {
                            int pdx = cx - came[current] % cells;
                            int pdz = cz - came[current] / cells;
                            if (pdx != dx[k] || pdz != dz[k])
                            {
                                cost += length * 20f; // no turning on a bridge
                            }
                        }
                    }

                    if (used[next])
                    {
                        cost *= 0.4f;
                    }

                    float tentative = g[current] + cost;
                    if (tentative < g[next])
                    {
                        g[next] = tentative;
                        came[next] = current;
                        float h = Mathf.Sqrt((nx - gx) * (nx - gx) + (nz - gz) * (nz - gz)) * PathCell * 0.4f;
                        open.Push(next, tentative + h);
                    }
                }
            }

            if (came[goal] < 0)
            {
                return null;
            }

            List<int> path = new List<int>();
            for (int c = goal; c >= 0; c = came[c])
            {
                path.Add(c);
                if (c == start)
                {
                    break;
                }
            }

            path.Reverse();
            return path;
        }

        // Runs of points over water, widened by two points each side so the bridge lands on the banks.
        private static List<Vector2Int> FindSpans(bool[] overWater)
        {
            List<Vector2Int> spans = new List<Vector2Int>();
            int i = 0;
            while (i < overWater.Length)
            {
                if (!overWater[i])
                {
                    i++;
                    continue;
                }

                int start = i;
                while (i < overWater.Length && overWater[i])
                {
                    i++;
                }

                int a = Mathf.Max(0, start - 2);
                int b = Mathf.Min(overWater.Length - 1, i + 1);
                if (spans.Count > 0 && a <= spans[spans.Count - 1].y + 2)
                {
                    spans[spans.Count - 1] = new Vector2Int(spans[spans.Count - 1].x, b);
                }
                else
                {
                    spans.Add(new Vector2Int(a, b));
                }
            }

            return spans;
        }

        private static List<Vector2> Chaikin(List<Vector2> points)
        {
            List<Vector2> result = new List<Vector2>(points.Count * 2) { points[0] };
            for (int i = 0; i < points.Count - 1; i++)
            {
                result.Add(Vector2.Lerp(points[i], points[i + 1], 0.25f));
                result.Add(Vector2.Lerp(points[i], points[i + 1], 0.75f));
            }

            result.Add(points[points.Count - 1]);
            return result;
        }

        private static List<Vector2> Resample(List<Vector2> points, float spacing)
        {
            List<Vector2> result = new List<Vector2> { points[0] };
            float carry = 0f;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector2 a = points[i];
                Vector2 b = points[i + 1];
                float length = Vector2.Distance(a, b);
                float d = spacing - carry;
                while (d <= length)
                {
                    result.Add(Vector2.Lerp(a, b, d / length));
                    d += spacing;
                }

                carry = length - (d - spacing);
            }

            if (Vector2.Distance(result[result.Count - 1], points[points.Count - 1]) > spacing * 0.3f)
            {
                result.Add(points[points.Count - 1]);
            }

            return result;
        }

        private void Flatten()
        {
            int resolution = data.HeightResolution;
            float step = size / (resolution - 1);
            float[,] heights = data.Heights;
            float max = data.MaxHeight;
            Dictionary<int, Vector3> best = new Dictionary<int, Vector3>();
            foreach (WorldRoad road in data.Roads)
            {
                float halfWidth = road.Width * 0.5f;
                float reach = halfWidth + 7f;
                for (int i = 0; i < road.Points.Count - 1; i++)
                {
                    if (road.OnBridge(i) && road.OnBridge(i + 1))
                    {
                        continue; // the bridge spans the river; leave the river bed alone
                    }

                    Vector3 a = road.Points[i];
                    Vector3 b = road.Points[i + 1];
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach + half) / step));
                    int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach + half) / step));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - reach + half) / step));
                    int z1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + reach + half) / step));
                    for (int z = z0; z <= z1; z++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            float d = SegmentDistance(x * step - half, z * step - half, a, b, out float t);
                            if (d > reach)
                            {
                                continue;
                            }

                            int index = z * resolution + x;
                            float edge = d - halfWidth;
                            if (!best.TryGetValue(index, out Vector3 old) || edge < old.x)
                            {
                                best[index] = new Vector3(edge, Mathf.Lerp(a.y, b.y, t), 0f);
                            }
                        }
                    }
                }
            }

            foreach (KeyValuePair<int, Vector3> pair in best)
            {
                int x = pair.Key % resolution;
                int z = pair.Key / resolution;
                float edge = pair.Value.x;
                float blend = edge <= 1f ? 1f : 1f - SmoothStep(1f, 7f, edge);
                float target = (pair.Value.y - 0.08f) / max;
                heights[z, x] = Mathf.Lerp(heights[z, x], target, blend);
            }
        }

        private void BuildEdgeGrid()
        {
            int n = Mathf.CeilToInt(size / EdgeCell);
            float[] edges = new float[n * n];
            byte[] kinds = new byte[n * n];
            for (int i = 0; i < edges.Length; i++)
            {
                edges[i] = 1000f;
            }

            const float reach = 24f;
            foreach (WorldRoad road in data.Roads)
            {
                float halfWidth = road.Width * 0.5f;
                for (int i = 0; i < road.Points.Count - 1; i++)
                {
                    Vector3 a = road.Points[i];
                    Vector3 b = road.Points[i + 1];
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - halfWidth + half) / EdgeCell));
                    int x1 = Mathf.Min(n - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach + halfWidth + half) / EdgeCell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - reach - halfWidth + half) / EdgeCell));
                    int z1 = Mathf.Min(n - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + reach + halfWidth + half) / EdgeCell));
                    for (int z = z0; z <= z1; z++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            float edge = SegmentDistance((x + 0.5f) * EdgeCell - half, (z + 0.5f) * EdgeCell - half, a, b, out _) - halfWidth;
                            int index = z * n + x;
                            if (edge < edges[index])
                            {
                                edges[index] = edge;
                                kinds[index] = road.Paved ? (byte)1 : (byte)2;
                            }
                        }
                    }
                }
            }

            data.RoadGrid = n;
            data.RoadEdge = edges;
            data.RoadKind = kinds;
        }

        private static float SegmentDistance(float x, float z, Vector3 a, Vector3 b, out float t)
        {
            float abx = b.x - a.x;
            float abz = b.z - a.z;
            float lengthSq = abx * abx + abz * abz;
            t = lengthSq > 0.0001f ? Mathf.Clamp01(((x - a.x) * abx + (z - a.z) * abz) / lengthSq) : 0f;
            float px = a.x + abx * t - x;
            float pz = a.z + abz * t - z;
            return Mathf.Sqrt(px * px + pz * pz);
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
                    System.Array.Resize(ref items, Count * 2);
                    System.Array.Resize(ref keys, Count * 2);
                }

                int i = Count++;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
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

            public int Pop()
            {
                int result = items[0];
                Count--;
                int lastItem = items[Count];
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

                items[i] = lastItem;
                keys[i] = lastKey;
                return result;
            }
        }
    }
}
