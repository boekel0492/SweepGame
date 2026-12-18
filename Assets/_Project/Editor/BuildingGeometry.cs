using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Geometry kernel for building pieces: convex prisms (optionally chamfered), rods, polygon clipping and
    /// rectangle holes. Pieces are described as flat "panels" (an outline in a 2D frame, holes, a thickness) and a
    /// tier style turns each panel into planks, sticks, masonry or plates. Pure maths, no editor API.
    /// </summary>
    public static class BuildingGeometry
    {
        public struct Frame
        {
            public Vector3 Origin;
            public Vector3 U;
            public Vector3 V;
            public Vector3 N;

            public Frame(Vector3 origin, Vector3 u, Vector3 v, Vector3 n)
            {
                Origin = origin;
                U = u.normalized;
                V = v.normalized;
                N = n.normalized;
            }

            public Vector3 Point(float u, float v, float w) => Origin + U * u + V * v + N * w;
            public Vector3 Point(Vector2 p, float w) => Origin + U * p.x + V * p.y + N * w;
        }

        public struct Rect2
        {
            public float U0, V0, U1, V1;

            public Rect2(float u0, float v0, float u1, float v1)
            {
                U0 = Mathf.Min(u0, u1);
                V0 = Mathf.Min(v0, v1);
                U1 = Mathf.Max(u0, u1);
                V1 = Mathf.Max(v0, v1);
            }
        }

        public struct UvMap
        {
            public Vector3 Grain;   // texture u follows this direction (wood grain, rod length)
            public float Scale;     // metres per texture repeat
            public Vector2 Offset;

            public UvMap(Vector3 grain, float scale, Vector2 offset)
            {
                Grain = grain;
                Scale = scale;
                Offset = offset;
            }
        }

        /// <summary>Flat-shaded mesh data with up to four submeshes.</summary>
        public sealed class MeshData
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int>[] Triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            public int SubmeshCount
            {
                get
                {
                    int count = 1;
                    for (int i = 0; i < Triangles.Length; i++)
                    {
                        if (Triangles[i].Count > 0)
                        {
                            count = i + 1;
                        }
                    }

                    return count;
                }
            }

            /// <summary>A planar convex polygon face, wound so its normal points along outward.</summary>
            public void Face(int submesh, IList<Vector3> points, Vector3 outward, UvMap map)
            {
                if (points.Count < 3)
                {
                    return;
                }

                Vector3 normal = Vector3.zero;
                for (int i = 1; i + 1 < points.Count; i++)
                {
                    normal += Vector3.Cross(points[i] - points[0], points[i + 1] - points[0]);
                }

                if (normal.sqrMagnitude < 1e-12f)
                {
                    return;
                }

                bool flip = Vector3.Dot(normal, outward) < 0f;
                normal = (flip ? -normal : normal).normalized;
                Vector3 grain = map.Grain - normal * Vector3.Dot(map.Grain, normal);
                if (grain.sqrMagnitude < 1e-4f)
                {
                    grain = Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right;
                    grain -= normal * Vector3.Dot(grain, normal);
                }

                grain.Normalize();
                Vector3 across = Vector3.Cross(normal, grain);
                float scale = Mathf.Max(0.01f, map.Scale);
                int start = Vertices.Count;
                foreach (Vector3 p in points)
                {
                    Vertices.Add(p);
                    Normals.Add(normal);
                    Uvs.Add(new Vector2(Vector3.Dot(p, grain) / scale + map.Offset.x, Vector3.Dot(p, across) / scale + map.Offset.y));
                }

                List<int> triangles = Triangles[Mathf.Clamp(submesh, 0, Triangles.Length - 1)];
                for (int i = 1; i + 1 < points.Count; i++)
                {
                    triangles.Add(start);
                    triangles.Add(flip ? start + i + 1 : start + i);
                    triangles.Add(flip ? start + i : start + i + 1);
                }
            }

            public void Append(MeshData other, Vector3 offset)
            {
                int start = Vertices.Count;
                foreach (Vector3 v in other.Vertices)
                {
                    Vertices.Add(v + offset);
                }

                Normals.AddRange(other.Normals);
                Uvs.AddRange(other.Uvs);
                for (int s = 0; s < Triangles.Length; s++)
                {
                    foreach (int index in other.Triangles[s])
                    {
                        Triangles[s].Add(index + start);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ polygons (2D, convex)

        public static float Area(List<Vector2> polygon)
        {
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                area += a.x * b.y - b.x * a.y;
            }

            return area * 0.5f;
        }

        public static Vector2 Centroid(List<Vector2> polygon)
        {
            Vector2 sum = Vector2.zero;
            foreach (Vector2 p in polygon)
            {
                sum += p;
            }

            return sum / Mathf.Max(1, polygon.Count);
        }

        /// <summary>Keeps the part of the polygon where dot(p, normal) &lt;= distance.</summary>
        public static List<Vector2> Clip(List<Vector2> polygon, Vector2 normal, float distance)
        {
            List<Vector2> output = new List<Vector2>();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                float da = Vector2.Dot(a, normal) - distance;
                float db = Vector2.Dot(b, normal) - distance;
                if (da <= 0f)
                {
                    output.Add(a);
                }

                if ((da < 0f && db > 0f) || (da > 0f && db < 0f))
                {
                    float t = da / (da - db);
                    output.Add(Vector2.Lerp(a, b, t));
                }
            }

            return Clean(output);
        }

        public static List<Vector2> ClipBox(List<Vector2> polygon, Rect2 box)
        {
            List<Vector2> result = Clip(polygon, new Vector2(-1f, 0f), -box.U0);
            result = Clip(result, new Vector2(1f, 0f), box.U1);
            result = Clip(result, new Vector2(0f, -1f), -box.V0);
            return Clip(result, new Vector2(0f, 1f), box.V1);
        }

        private static List<Vector2> Clean(List<Vector2> polygon)
        {
            List<Vector2> output = new List<Vector2>();
            foreach (Vector2 p in polygon)
            {
                if (output.Count == 0 || (output[output.Count - 1] - p).sqrMagnitude > 1e-8f)
                {
                    output.Add(p);
                }
            }

            if (output.Count > 1 && (output[0] - output[output.Count - 1]).sqrMagnitude <= 1e-8f)
            {
                output.RemoveAt(output.Count - 1);
            }

            return output;
        }

        /// <summary>Convex polygon minus an axis-aligned rectangle, as up to four convex pieces.</summary>
        public static List<List<Vector2>> Subtract(List<Vector2> polygon, Rect2 hole)
        {
            List<List<Vector2>> pieces = new List<List<Vector2>>();
            AddPiece(pieces, Clip(polygon, new Vector2(1f, 0f), hole.U0));
            AddPiece(pieces, Clip(polygon, new Vector2(-1f, 0f), -hole.U1));
            List<Vector2> middle = Clip(Clip(polygon, new Vector2(-1f, 0f), -hole.U0), new Vector2(1f, 0f), hole.U1);
            AddPiece(pieces, Clip(middle, new Vector2(0f, 1f), hole.V0));
            AddPiece(pieces, Clip(middle, new Vector2(0f, -1f), -hole.V1));
            return pieces;
        }

        public static List<List<Vector2>> Subtract(List<Vector2> polygon, IList<Rect2> holes)
        {
            List<List<Vector2>> pieces = new List<List<Vector2>>();
            AddPiece(pieces, polygon);
            if (holes == null)
            {
                return pieces;
            }

            foreach (Rect2 hole in holes)
            {
                List<List<Vector2>> next = new List<List<Vector2>>();
                foreach (List<Vector2> piece in pieces)
                {
                    next.AddRange(Subtract(piece, hole));
                }

                pieces = next;
            }

            return pieces;
        }

        private static void AddPiece(List<List<Vector2>> pieces, List<Vector2> piece)
        {
            if (piece != null && piece.Count >= 3 && Mathf.Abs(Area(piece)) > 1e-4f)
            {
                pieces.Add(piece);
            }
        }

        /// <summary>Moves every edge inward by distance (convex polygons only).</summary>
        public static List<Vector2> Inset(List<Vector2> polygon, float distance)
        {
            int n = polygon.Count;
            float sign = Area(polygon) >= 0f ? 1f : -1f;
            List<Vector2> output = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = polygon[(i + n - 1) % n];
                Vector2 cur = polygon[i];
                Vector2 next = polygon[(i + 1) % n];
                Vector2 n0 = InwardNormal(prev, cur, sign);
                Vector2 n1 = InwardNormal(cur, next, sign);
                // Intersection of the two offset lines.
                Vector2 p0 = prev + n0 * distance;
                Vector2 d0 = cur - prev;
                Vector2 p1 = cur + n1 * distance;
                Vector2 d1 = next - cur;
                float cross = d0.x * d1.y - d0.y * d1.x;
                if (Mathf.Abs(cross) < 1e-8f)
                {
                    output.Add(cur + n0 * distance);
                    continue;
                }

                Vector2 delta = p1 - p0;
                float t = (delta.x * d1.y - delta.y * d1.x) / cross;
                output.Add(p0 + d0 * t);
            }

            return output;
        }

        private static Vector2 InwardNormal(Vector2 a, Vector2 b, float sign)
        {
            Vector2 d = (b - a).normalized;
            return new Vector2(-d.y, d.x) * sign;
        }

        /// <summary>Smallest distance from the centroid to an edge: how far a convex polygon can be inset.</summary>
        public static float InRadius(List<Vector2> polygon)
        {
            Vector2 c = Centroid(polygon);
            float best = float.MaxValue;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                Vector2 d = (b - a).normalized;
                Vector2 n = new Vector2(-d.y, d.x);
                best = Mathf.Min(best, Mathf.Abs(Vector2.Dot(c - a, n)));
            }

            return best;
        }

        /// <summary>The part of segment a-b inside a convex polygon (Cyrus-Beck), as parameters t0..t1.</summary>
        public static bool ClipSegment(List<Vector2> polygon, Vector2 a, Vector2 b, out float t0, out float t1)
        {
            t0 = 0f;
            t1 = 1f;
            float sign = Area(polygon) >= 0f ? 1f : -1f;
            Vector2 d = b - a;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 p = polygon[i];
                Vector2 q = polygon[(i + 1) % polygon.Count];
                Vector2 inward = InwardNormal(p, q, sign);
                float num = Vector2.Dot(a - p, inward);
                float den = Vector2.Dot(d, inward);
                if (Mathf.Abs(den) < 1e-9f)
                {
                    if (num < 0f)
                    {
                        return false;
                    }

                    continue;
                }

                float t = -num / den;
                if (den > 0f)
                {
                    t0 = Mathf.Max(t0, t);
                }
                else
                {
                    t1 = Mathf.Min(t1, t);
                }

                if (t0 > t1)
                {
                    return false;
                }
            }

            return t1 - t0 > 1e-4f;
        }

        /// <summary>Segment pieces left after cutting out rectangular holes.</summary>
        public static List<Vector2[]> CutSegment(Vector2 a, Vector2 b, IList<Rect2> holes)
        {
            List<Vector2[]> pieces = new List<Vector2[]> { new[] { a, b } };
            if (holes == null)
            {
                return pieces;
            }

            foreach (Rect2 hole in holes)
            {
                List<Vector2[]> next = new List<Vector2[]>();
                List<Vector2> box = new List<Vector2> { new Vector2(hole.U0, hole.V0), new Vector2(hole.U1, hole.V0), new Vector2(hole.U1, hole.V1), new Vector2(hole.U0, hole.V1) };
                foreach (Vector2[] piece in pieces)
                {
                    if (!ClipSegment(box, piece[0], piece[1], out float t0, out float t1))
                    {
                        next.Add(piece);
                        continue;
                    }

                    Vector2 d = piece[1] - piece[0];
                    if (t0 > 1e-3f)
                    {
                        next.Add(new[] { piece[0], piece[0] + d * t0 });
                    }

                    if (t1 < 1f - 1e-3f)
                    {
                        next.Add(new[] { piece[0] + d * t1, piece[1] });
                    }
                }

                pieces = next;
            }

            return pieces;
        }

        // ------------------------------------------------------------------ solids

        /// <summary>A convex polygon extruded from w0 to w1 along the frame normal; chamfer bevels its edges.</summary>
        public static void Prism(MeshData mesh, int submesh, List<Vector2> polygon, Frame frame, float w0, float w1, UvMap map, float chamfer = 0f)
        {
            if (polygon == null || polygon.Count < 3 || w1 - w0 < 1e-4f)
            {
                return;
            }

            float maxChamfer = Mathf.Min(InRadius(polygon) * 0.45f, (w1 - w0) * 0.45f);
            chamfer = Mathf.Clamp(chamfer, 0f, maxChamfer);
            List<Vector3[]> rings = new List<Vector3[]>();
            if (chamfer > 1e-4f)
            {
                List<Vector2> inner = Inset(polygon, chamfer);
                rings.Add(Ring(frame, inner, w0));
                rings.Add(Ring(frame, polygon, w0 + chamfer));
                rings.Add(Ring(frame, polygon, w1 - chamfer));
                rings.Add(Ring(frame, inner, w1));
            }
            else
            {
                rings.Add(Ring(frame, polygon, w0));
                rings.Add(Ring(frame, polygon, w1));
            }

            Vector3 center = frame.Point(Centroid(polygon), (w0 + w1) * 0.5f);
            Vector3[] quad = new Vector3[4];
            for (int r = 0; r + 1 < rings.Count; r++)
            {
                Vector3[] a = rings[r];
                Vector3[] b = rings[r + 1];
                for (int i = 0; i < a.Length; i++)
                {
                    int j = (i + 1) % a.Length;
                    quad[0] = a[i];
                    quad[1] = a[j];
                    quad[2] = b[j];
                    quad[3] = b[i];
                    Vector3 mid = (quad[0] + quad[1] + quad[2] + quad[3]) * 0.25f;
                    mesh.Face(submesh, quad, mid - center, map);
                }
            }

            mesh.Face(submesh, rings[0], -frame.N, map);
            mesh.Face(submesh, rings[rings.Count - 1], frame.N, map);
        }

        private static Vector3[] Ring(Frame frame, List<Vector2> polygon, float w)
        {
            Vector3[] ring = new Vector3[polygon.Count];
            for (int i = 0; i < polygon.Count; i++)
            {
                ring[i] = frame.Point(polygon[i], w);
            }

            return ring;
        }

        public static void Box(MeshData mesh, int submesh, Vector3 center, Vector3 size, UvMap map, float chamfer = 0f)
        {
            Frame frame = new Frame(center, Vector3.right, Vector3.forward, Vector3.up);
            List<Vector2> rect = RectPolygon(-size.x * 0.5f, -size.z * 0.5f, size.x * 0.5f, size.z * 0.5f);
            Prism(mesh, submesh, rect, frame, -size.y * 0.5f, size.y * 0.5f, map, chamfer);
        }

        public static List<Vector2> RectPolygon(float u0, float v0, float u1, float v1)
        {
            return new List<Vector2> { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
        }

        /// <summary>A round stick from a to b with a slight random twist; ends capped.</summary>
        public static void Rod(MeshData mesh, int submesh, Vector3 a, Vector3 b, float radius, int sides, UvMap map, System.Random random)
        {
            Vector3 axis = b - a;
            float length = axis.magnitude;
            if (length < 1e-3f)
            {
                return;
            }

            axis /= length;
            Vector3 side = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) < 0.95f ? Vector3.Cross(axis, Vector3.up).normalized : Vector3.Cross(axis, Vector3.right).normalized;
            Vector3 up = Vector3.Cross(side, axis);
            float twist = (float)random.NextDouble() * Mathf.PI * 2f;
            // Natural sticks are a little uneven: three rings with a slightly different radius in the middle.
            float[] along = { 0f, 0.5f, 1f };
            float[] scale = { 1f, 0.9f + (float)random.NextDouble() * 0.2f, 0.85f + (float)random.NextDouble() * 0.1f };
            Vector3 sag = (side * ((float)random.NextDouble() - 0.5f) + up * ((float)random.NextDouble() - 0.5f)) * Mathf.Min(0.03f, length * 0.01f);
            Vector3[][] rings = new Vector3[along.Length][];
            for (int r = 0; r < along.Length; r++)
            {
                Vector3 center = a + axis * (length * along[r]) + (r == 1 ? sag : Vector3.zero);
                rings[r] = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = twist + i * Mathf.PI * 2f / sides;
                    rings[r][i] = center + (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (radius * scale[r]);
                }
            }

            UvMap rodMap = new UvMap(axis, map.Scale, map.Offset + new Vector2((float)random.NextDouble(), (float)random.NextDouble()));
            Vector3[] quad = new Vector3[4];
            for (int r = 0; r + 1 < rings.Length; r++)
            {
                Vector3 ringCenter = a + axis * (length * (along[r] + along[r + 1]) * 0.5f);
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    quad[0] = rings[r][i];
                    quad[1] = rings[r][j];
                    quad[2] = rings[r + 1][j];
                    quad[3] = rings[r + 1][i];
                    Vector3 mid = (quad[0] + quad[1] + quad[2] + quad[3]) * 0.25f;
                    Vector3 outward = mid - ringCenter;
                    outward -= axis * Vector3.Dot(outward, axis);
                    mesh.Face(submesh, quad, outward, rodMap);
                }
            }

            mesh.Face(submesh, rings[0], -axis, new UvMap(side, map.Scale * 0.5f, map.Offset));
            mesh.Face(submesh, rings[rings.Length - 1], axis, new UvMap(side, map.Scale * 0.5f, map.Offset));
        }

        // ------------------------------------------------------------------ feature edges (blueprint drawings)

        /// <summary>
        /// Edges where the surface folds (or ends): the lines of a technical drawing. Returns pairs of points and,
        /// per line, the normals of the two faces that meet there (equal for open edges).
        /// </summary>
        public static void FeatureEdges(MeshData mesh, float minAngle, List<Vector3> lines, List<Vector3> normals)
        {
            Dictionary<long, List<int>> byKey = new Dictionary<long, List<int>>();
            List<Vector3> ea = new List<Vector3>();
            List<Vector3> eb = new List<Vector3>();
            List<Vector3> en = new List<Vector3>();
            for (int s = 0; s < mesh.Triangles.Length; s++)
            {
                List<int> triangles = mesh.Triangles[s];
                for (int t = 0; t + 2 < triangles.Count; t += 3)
                {
                    Vector3 n = mesh.Normals[triangles[t]];
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 a = mesh.Vertices[triangles[t + k]];
                        Vector3 b = mesh.Vertices[triangles[t + (k + 1) % 3]];
                        ea.Add(a);
                        eb.Add(b);
                        en.Add(n);
                    }
                }
            }

            // Group equal edges (either direction) by quantised endpoints.
            for (int i = 0; i < ea.Count; i++)
            {
                long key = EdgeKey(ea[i], eb[i]);
                if (!byKey.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>();
                    byKey[key] = list;
                }

                list.Add(i);
            }

            float cos = Mathf.Cos(minAngle * Mathf.Deg2Rad);
            HashSet<long> emitted = new HashSet<long>();
            foreach (KeyValuePair<long, List<int>> pair in byKey)
            {
                List<int> list = pair.Value;
                Vector3 n0 = en[list[0]];
                Vector3 n1 = n0;
                bool feature = list.Count == 1;
                for (int i = 1; i < list.Count; i++)
                {
                    if (Vector3.Dot(en[list[i]], n0) < cos)
                    {
                        feature = true;
                        n1 = en[list[i]];
                    }
                }

                // Diagonals inside a flat quad are shared by two triangles with the same normal: not a line.
                if (!feature || !emitted.Add(pair.Key))
                {
                    continue;
                }

                lines.Add(ea[list[0]]);
                lines.Add(eb[list[0]]);
                normals.Add(n0);
                normals.Add(n1);
            }
        }

        private static long EdgeKey(Vector3 a, Vector3 b)
        {
            long ka = PointKey(a);
            long kb = PointKey(b);
            if (ka > kb)
            {
                long swap = ka;
                ka = kb;
                kb = swap;
            }

            unchecked
            {
                return ka * 1000003L + kb;
            }
        }

        private static long PointKey(Vector3 p)
        {
            long x = (long)Mathf.Round(p.x * 500f) + 100000;
            long y = (long)Mathf.Round(p.y * 500f) + 100000;
            long z = (long)Mathf.Round(p.z * 500f) + 100000;
            unchecked
            {
                return (x * 73856093L) ^ (y * 19349663L) ^ (z * 83492791L);
            }
        }
    }
}
