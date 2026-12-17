using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Builds the meshes for inland water (river strips and flat lake surfaces) and for bridges
    /// (concrete road bridges and wooden trail bridges) from the generated world data.
    /// </summary>
    public static class WorldMeshes
    {
        private const int MaxVertices = 60000;

        // ---------------------------------------------------------------- mesh writer
        private sealed class Builder
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
            public readonly List<Mesh> Done = new List<Mesh>();
            private readonly string name;

            public Builder(string name)
            {
                this.name = name;
            }

            public void Reserve(int vertices)
            {
                if (Vertices.Count + vertices > MaxVertices)
                {
                    Flush();
                }
            }

            /// <summary>Quad a-b-c-d (in order around its edge), facing along outward.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                Reserve(4);
                int i = Vertices.Count;
                Vertices.Add(a);
                Vertices.Add(b);
                Vertices.Add(c);
                Vertices.Add(d);
                Uvs.Add(ua);
                Uvs.Add(ub);
                Uvs.Add(uc);
                Uvs.Add(ud);
                Vector3 n = outward.normalized;
                Normals.Add(n);
                Normals.Add(n);
                Normals.Add(n);
                Normals.Add(n);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) >= 0f)
                {
                    Triangles.Add(i);
                    Triangles.Add(i + 1);
                    Triangles.Add(i + 2);
                    Triangles.Add(i);
                    Triangles.Add(i + 2);
                    Triangles.Add(i + 3);
                }
                else
                {
                    Triangles.Add(i);
                    Triangles.Add(i + 2);
                    Triangles.Add(i + 1);
                    Triangles.Add(i);
                    Triangles.Add(i + 3);
                    Triangles.Add(i + 2);
                }
            }

            /// <summary>Oriented box: centre, half extents along right/up/forward.</summary>
            public void Box(Vector3 centre, Vector3 right, Vector3 up, Vector3 forward, Vector3 halfSize, float uvScale)
            {
                Vector3 r = right.normalized * halfSize.x;
                Vector3 u = up.normalized * halfSize.y;
                Vector3 f = forward.normalized * halfSize.z;
                float w = halfSize.x * 2f / uvScale;
                float h = halfSize.y * 2f / uvScale;
                float l = halfSize.z * 2f / uvScale;
                Vector3 p000 = centre - r - u - f, p100 = centre + r - u - f, p010 = centre - r + u - f, p110 = centre + r + u - f;
                Vector3 p001 = centre - r - u + f, p101 = centre + r - u + f, p011 = centre - r + u + f, p111 = centre + r + u + f;
                Quad(p010, p110, p111, p011, u, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, l), new Vector2(0, l));
                Quad(p000, p100, p101, p001, -u, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, l), new Vector2(0, l));
                Quad(p100, p110, p111, p101, r, new Vector2(0, 0), new Vector2(h, 0), new Vector2(h, l), new Vector2(0, l));
                Quad(p000, p010, p011, p001, -r, new Vector2(0, 0), new Vector2(h, 0), new Vector2(h, l), new Vector2(0, l));
                Quad(p001, p101, p111, p011, f, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h));
                Quad(p000, p100, p110, p010, -f, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h));
            }

            public void Flush()
            {
                if (Vertices.Count == 0)
                {
                    return;
                }

                Mesh mesh = new Mesh { name = name };
                mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(Vertices);
                mesh.SetNormals(Normals);
                mesh.SetUVs(0, Uvs);
                mesh.SetTriangles(Triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                Done.Add(mesh);
                Vertices.Clear();
                Normals.Clear();
                Uvs.Clear();
                Triangles.Clear();
            }

            public List<Mesh> Finish()
            {
                Flush();
                return Done;
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        // ---------------------------------------------------------------- rivers
        /// <summary>
        /// One flat-across, sloping-along strip per river. The strip is wider than the channel so its edges
        /// tuck under the banks; UV x runs across (metres), UV y downstream (metres) for the flow shader.
        /// </summary>
        public static List<Mesh> Rivers(WorldData data)
        {
            Builder builder = new Builder("River");
            if (data.Rivers == null)
            {
                return builder.Finish();
            }

            foreach (WorldRiver river in data.Rivers)
            {
                List<Vector3> p = river.Points;
                int i = 0;
                while (i < p.Count - 1)
                {
                    // A run of points that are neither in a lake nor already at sea level.
                    while (i < p.Count && (river.InLake[i] || p[i].y <= data.SeaLevel + 0.02f))
                    {
                        i++;
                    }

                    int start = i;
                    while (i < p.Count && !river.InLake[i] && p[i].y > data.SeaLevel + 0.02f)
                    {
                        i++;
                    }

                    // Run one point into the lake/sea so the strip meets it.
                    int end = Mathf.Min(p.Count - 1, i);
                    if (start > 0)
                    {
                        start--;
                    }

                    if (end - start >= 1)
                    {
                        AddRiverRun(builder, river, start, end);
                    }
                }
            }

            return builder.Finish();
        }

        private static void AddRiverRun(Builder builder, WorldRiver river, int start, int end)
        {
            List<Vector3> p = river.Points;
            float distance = 0f;
            Vector3 prevLeft = Vector3.zero, prevRight = Vector3.zero, prevMid = Vector3.zero;
            float prevHalf = 0f;
            for (int i = start; i <= end; i++)
            {
                Vector3 tangent = Flat(p[Mathf.Min(end, i + 1)] - p[Mathf.Max(start, i - 1)]).normalized;
                if (tangent == Vector3.zero)
                {
                    tangent = Vector3.forward;
                }

                Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
                float halfWidth = river.Widths[i] * 0.5f + 5f;
                Vector3 point = p[i];
                Vector3 left = point - right * halfWidth;
                Vector3 rightPoint = point + right * halfWidth;
                if (i > start)
                {
                    float step = Flat(point - prevMid).magnitude;
                    float d0 = distance;
                    float d1 = distance + step;
                    builder.Quad(prevLeft, prevMid, point, left, Vector3.up,
                        new Vector2(-prevHalf, d0), new Vector2(0f, d0), new Vector2(0f, d1), new Vector2(-halfWidth, d1));
                    builder.Quad(prevMid, prevRight, rightPoint, point, Vector3.up,
                        new Vector2(0f, d0), new Vector2(prevHalf, d0), new Vector2(halfWidth, d1), new Vector2(0f, d1));
                    distance = d1;
                }

                prevLeft = left;
                prevRight = rightPoint;
                prevMid = point;
                prevHalf = halfWidth;
            }
        }

        // ---------------------------------------------------------------- lakes
        /// <summary>Flat lake surfaces from the water grid, grown two cells under the shore.</summary>
        public static List<Mesh> Lakes(WorldData data)
        {
            Builder builder = new Builder("Lake");
            if (data.WaterKind == null)
            {
                return builder.Finish();
            }

            int n = data.WaterGrid;
            float cell = WorldWater.WaterCell;
            float half = data.Size * 0.5f;
            float[] level = new float[n * n];
            for (int i = 0; i < level.Length; i++)
            {
                level[i] = data.WaterKind[i] == 2 ? data.WaterLevel[i] : float.MinValue;
            }

            float[] next = new float[level.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                System.Array.Copy(level, next, level.Length);
                for (int z = 1; z < n - 1; z++)
                {
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = z * n + x;
                        if (level[i] > float.MinValue)
                        {
                            continue;
                        }

                        float best = Mathf.Max(Mathf.Max(level[i - 1], level[i + 1]), Mathf.Max(level[i - n], level[i + n]));
                        if (best <= float.MinValue)
                        {
                            continue;
                        }

                        // Only grow under ground that is higher than the lake (never over an outlet river).
                        float ground = WorldGenerator.SampleHeight(data, (x + 0.5f) * cell - half, (z + 0.5f) * cell - half);
                        if (ground > best - 0.2f)
                        {
                            next[i] = best;
                        }
                    }
                }

                System.Array.Copy(next, level, level.Length);
            }

            for (int z = 0; z < n; z++)
            {
                int x = 0;
                while (x < n)
                {
                    float l = level[z * n + x];
                    if (l <= float.MinValue)
                    {
                        x++;
                        continue;
                    }

                    int run = x;
                    while (run + 1 < n && Mathf.Approximately(level[z * n + run + 1], l))
                    {
                        run++;
                    }

                    float x0 = x * cell - half;
                    float x1 = (run + 1) * cell - half;
                    float z0 = z * cell - half;
                    float z1 = (z + 1) * cell - half;
                    builder.Quad(new Vector3(x0, l, z0), new Vector3(x1, l, z0), new Vector3(x1, l, z1), new Vector3(x0, l, z1), Vector3.up,
                        new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1));
                    x = run + 1;
                }
            }

            return builder.Finish();
        }

        // ---------------------------------------------------------------- bridges
        /// <summary>Concrete bridges for paved roads and wooden ones for trails. Meshes double as colliders.</summary>
        public static void Bridges(WorldData data, out List<Mesh> concrete, out List<Mesh> wood)
        {
            Builder stone = new Builder("BridgeConcrete");
            Builder timber = new Builder("BridgeWood");
            if (data.Roads != null)
            {
                foreach (WorldRoad road in data.Roads)
                {
                    foreach (Vector2Int span in road.Bridges)
                    {
                        int a = Mathf.Max(0, span.x - 1);
                        int b = Mathf.Min(road.Points.Count - 1, span.y + 1);
                        if (b - a < 1)
                        {
                            continue;
                        }

                        if (road.Paved)
                        {
                            ConcreteBridge(stone, data, road, a, b);
                        }
                        else
                        {
                            WoodenBridge(timber, data, road, a, b);
                        }
                    }
                }
            }

            concrete = stone.Finish();
            wood = timber.Finish();
        }

        private static void Frame(List<Vector3> p, int i, int a, int b, out Vector3 right, out Vector3 forward)
        {
            forward = Flat(p[Mathf.Min(b, i + 1)] - p[Mathf.Max(a, i - 1)]).normalized;
            if (forward == Vector3.zero)
            {
                forward = Vector3.forward;
            }

            right = new Vector3(forward.z, 0f, -forward.x);
        }

        // Deck slab with parapets, extruded along the road, on piers with a cap beam.
        private static void ConcreteBridge(Builder builder, WorldData data, WorldRoad road, int a, int b)
        {
            List<Vector3> p = road.Points;
            float hw = road.Width * 0.5f + 0.5f;
            const float wall = 0.32f;
            const float wallHeight = 0.9f;
            const float slab = 1.0f;
            const float uv = 2.5f;
            Vector2[] profile =
            {
                new Vector2(hw, 0f), new Vector2(-hw, 0f), new Vector2(-hw, wallHeight), new Vector2(-hw - wall, wallHeight),
                new Vector2(-hw - wall, -slab), new Vector2(hw + wall, -slab), new Vector2(hw + wall, wallHeight), new Vector2(hw, wallHeight)
            };

            Vector3[] prevRing = null;
            float distance = 0f;
            float sinceTop = 0f;
            Vector3 prevPoint = Vector3.zero;
            for (int i = a; i <= b; i++)
            {
                Frame(p, i, a, b, out Vector3 right, out Vector3 forward);
                Vector3 top = p[i] - Vector3.up * 0.06f;
                Vector3[] ring = new Vector3[profile.Length];
                for (int k = 0; k < profile.Length; k++)
                {
                    ring[k] = top + right * profile[k].x + Vector3.up * profile[k].y;
                }

                if (prevRing != null)
                {
                    float step = (p[i] - prevPoint).magnitude;
                    float perimeter = 0f;
                    for (int k = 0; k < profile.Length; k++)
                    {
                        int k1 = (k + 1) % profile.Length;
                        Vector2 e = profile[k1] - profile[k];
                        Vector3 outward = right * e.y + Vector3.up * -e.x;
                        float u0 = perimeter / uv;
                        perimeter += e.magnitude;
                        float u1 = perimeter / uv;
                        float v0 = distance / uv;
                        float v1 = (distance + step) / uv;
                        builder.Quad(prevRing[k], prevRing[k1], ring[k1], ring[k], outward,
                            new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                    }

                    distance += step;
                    sinceTop += step;
                }

                if (i == a || i == b)
                {
                    Vector3 face = i == a ? -forward : forward;
                    Cap(builder, top, right, face, -hw - wall, -hw, 0f, wallHeight, uv);
                    Cap(builder, top, right, face, hw, hw + wall, 0f, wallHeight, uv);
                    Cap(builder, top, right, face, -hw - wall, hw + wall, -slab, 0f, uv);
                }

                // Piers roughly every 14 m where the ground falls away under the deck.
                if (i > a && i < b && sinceTop >= 14f)
                {
                    float ground = Mathf.Min(
                        WorldGenerator.SampleHeight(data, top.x + right.x * (hw - 1.2f), top.z + right.z * (hw - 1.2f)),
                        WorldGenerator.SampleHeight(data, top.x - right.x * (hw - 1.2f), top.z - right.z * (hw - 1.2f)));
                    float drop = top.y - slab - ground;
                    if (drop > 1.5f)
                    {
                        sinceTop = 0f;
                        builder.Box(top + Vector3.up * (-slab - 0.35f), right, Vector3.up, forward, new Vector3(hw + 0.1f, 0.35f, 0.55f), uv);
                        float bottom = ground - 2f;
                        float height = (top.y - slab - 0.7f) - bottom;
                        foreach (float side in new[] { -1f, 1f })
                        {
                            Vector3 column = top + right * (side * (hw - 1.4f));
                            column.y = bottom + height * 0.5f;
                            builder.Box(column, right, Vector3.up, forward, new Vector3(0.5f, height * 0.5f, 0.5f), uv);
                        }
                    }
                }

                prevRing = ring;
                prevPoint = p[i];
            }
        }

        private static void Cap(Builder builder, Vector3 top, Vector3 right, Vector3 face, float x0, float x1, float y0, float y1, float uv)
        {
            Vector3 a = top + right * x0 + Vector3.up * y0;
            Vector3 b = top + right * x1 + Vector3.up * y0;
            Vector3 c = top + right * x1 + Vector3.up * y1;
            Vector3 d = top + right * x0 + Vector3.up * y1;
            builder.Quad(a, b, c, d, face, new Vector2(x0 / uv, y0 / uv), new Vector2(x1 / uv, y0 / uv), new Vector2(x1 / uv, y1 / uv), new Vector2(x0 / uv, y1 / uv));
        }

        // Plank deck on two stringers, post-and-rail railings, and timber trestles down to the river bed.
        private static void WoodenBridge(Builder builder, WorldData data, WorldRoad road, int a, int b)
        {
            List<Vector3> p = road.Points;
            float hw = road.Width * 0.5f + 0.15f;
            const float uv = 1.6f;
            float sincePost = 99f;
            float sinceTrestle = 0f;
            for (int i = a; i < b; i++)
            {
                Vector3 p0 = p[i] + Vector3.up * 0.02f;
                Vector3 p1 = p[i + 1] + Vector3.up * 0.02f;
                Vector3 along = p1 - p0;
                float length = along.magnitude;
                if (length < 0.01f)
                {
                    continue;
                }

                Vector3 forward = along / length;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                Vector3 up = Vector3.Cross(forward, right).normalized;
                Vector3 mid = (p0 + p1) * 0.5f;

                // Planks across the deck (the wood grain runs across, so build them as short boxes).
                int planks = Mathf.Max(1, Mathf.RoundToInt(length / 0.32f));
                float plankLength = length / planks;
                for (int k = 0; k < planks; k++)
                {
                    Vector3 centre = p0 + forward * (plankLength * (k + 0.5f)) - up * 0.06f;
                    float jitter = Mathf.Sin(i * 12.9898f + k * 78.233f) * 0.012f;
                    builder.Box(centre + up * jitter, forward, up, right, new Vector3(plankLength * 0.47f, 0.05f, hw), uv);
                }

                // Two stringers under the planks.
                foreach (float side in new[] { -1f, 1f })
                {
                    builder.Box(mid + right * (side * (hw - 0.35f)) - up * 0.3f, right, up, forward, new Vector3(0.12f, 0.19f, length * 0.5f + 0.06f), uv);
                }

                // Railings: top and mid rail on both sides.
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 rail = mid + right * (side * (hw - 0.06f));
                    builder.Box(rail + up * 1.0f, right, up, forward, new Vector3(0.05f, 0.05f, length * 0.5f + 0.04f), uv);
                    builder.Box(rail + up * 0.52f, right, up, forward, new Vector3(0.035f, 0.04f, length * 0.5f + 0.04f), uv);
                }

                sincePost += length;
                if (sincePost >= 2.2f || i == a)
                {
                    sincePost = 0f;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        builder.Box(p0 + right * (side * (hw - 0.06f)) + Vector3.up * 0.5f, right, Vector3.up, forward, new Vector3(0.065f, 0.58f, 0.065f), uv);
                    }
                }

                sinceTrestle += length;
                if (sinceTrestle >= 4.5f)
                {
                    float ground = WorldGenerator.SampleHeight(data, p0.x, p0.z);
                    float drop = p0.y - ground;
                    if (drop > 0.9f)
                    {
                        sinceTrestle = 0f;
                        float bottom = ground - 1f;
                        float top = p0.y - 0.45f;
                        foreach (float side in new[] { -1f, 1f })
                        {
                            Vector3 post = p0 + right * (side * (hw - 0.35f));
                            post.y = (top + bottom) * 0.5f;
                            builder.Box(post, right, Vector3.up, forward, new Vector3(0.12f, (top - bottom) * 0.5f, 0.12f), uv);
                        }

                        Vector3 beam = p0;
                        beam.y = top - 0.08f;
                        builder.Box(beam, right, Vector3.up, forward, new Vector3(hw - 0.15f, 0.09f, 0.11f), uv);
                    }
                }
            }
        }
    }
}
