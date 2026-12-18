using System.Collections.Generic;
using UnityEngine;
using static Sweep.EditorTools.BuildingGeometry;

namespace Sweep.EditorTools
{
    /// <summary>
    /// What every building piece is made of (flat panels in piece space) and how each tier dresses a panel:
    /// twig = lashed sticks, wood = planks on battens, stone = masonry slab with dressed openings,
    /// metal = sheet in a steel frame with ribs, armored = a core slab clad in bolted plates.
    /// Submesh 0 is a tier's main material, 1 its secondary, 2 hardware (doors).
    /// </summary>
    public static class BuildingShapes
    {
        public enum Style
        {
            Twig = 0,
            Wood = 1,
            Stone = 2,
            Metal = 3,
            Armored = 4,
            Drawing = 5   // clean wood planks without bevels or jitter: the blueprint line drawing
        }

        public sealed class Panel
        {
            public List<Vector2> Outline;
            public List<Rect2> Holes = new List<Rect2>();
            public Frame Frame;
            public float W0;
            public float W1;
            public bool AlongV = true;   // planks / sheets run along the frame's V axis
            public bool Post;            // a single beam rather than a surface
        }

        public const float FoundationDepth = 2.5f;
        public const float TopSlab = 0.35f;

        public static float WallThickness(Style style)
        {
            switch (style)
            {
                case Style.Twig: return 0.14f;
                case Style.Stone: return 0.3f;
                case Style.Metal: return 0.22f;
                case Style.Armored: return 0.36f;
                default: return 0.2f;
            }
        }

        public static float FloorThickness(Style style)
        {
            switch (style)
            {
                case Style.Twig: return 0.12f;
                case Style.Stone: return 0.24f;
                case Style.Metal: return 0.18f;
                case Style.Armored: return 0.28f;
                default: return 0.16f;
            }
        }

        public static float UvScale(Style style)
        {
            switch (style)
            {
                case Style.Twig: return 0.7f;
                case Style.Stone: return 2.2f;
                case Style.Metal: return 1.4f;
                case Style.Armored: return 1.1f;
                default: return 1.5f;
            }
        }

        // ------------------------------------------------------------------ pieces as panels

        private static readonly Vector2[] SquareCell =
        {
            new Vector2(-1.5f, -1.5f), new Vector2(1.5f, -1.5f), new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f)
        };

        private static readonly Vector2[] TriangleCell =
        {
            new Vector2(0f, 1.7320508f), new Vector2(-1.5f, -0.8660254f), new Vector2(1.5f, -0.8660254f)
        };

        public static List<Vector2> Cell(bool triangle) => new List<Vector2>(triangle ? TriangleCell : SquareCell);

        private static Frame Ground(float y) => new Frame(new Vector3(0f, y, 0f), Vector3.right, Vector3.forward, Vector3.up);

        private static Panel Horizontal(List<Vector2> outline, float y, float thickness, bool alongZ = false)
        {
            return new Panel { Outline = outline, Frame = Ground(y), W0 = -thickness, W1 = 0f, AlongV = alongZ };
        }

        /// <summary>Vertical panel standing on the line from a to b (x, z) at height y, outward = right of a-to-b.</summary>
        private static Panel Upright(Vector2 a, Vector2 b, float y0, float y1, float w0, float w1, bool alongV = true)
        {
            Vector2 d = b - a;
            float length = d.magnitude;
            d /= length;
            Vector3 u = new Vector3(d.x, 0f, d.y);
            Vector3 n = new Vector3(d.y, 0f, -d.x);
            return new Panel
            {
                Outline = RectPolygon(0f, y0, length, y1),
                Frame = new Frame(new Vector3(a.x, 0f, a.y), u, Vector3.up, n),
                W0 = w0,
                W1 = w1,
                AlongV = alongV
            };
        }

        private static Panel PostPanel(Vector3 bottom, float height, float size)
        {
            return new Panel
            {
                Outline = RectPolygon(-size * 0.5f, 0f, size * 0.5f, height),
                Frame = new Frame(bottom, Vector3.right, Vector3.up, Vector3.forward),
                W0 = -size * 0.5f,
                W1 = size * 0.5f,
                Post = true
            };
        }

        /// <summary>A sloped planar facet (roof, ramp): points in piece space, U along the given eave direction.</summary>
        private static Panel Facet(IList<Vector3> points, Vector3 eave, float thickness)
        {
            Vector3 normal = Vector3.Cross(points[1] - points[0], points[2] - points[0]).normalized;
            if (normal.y < 0f)
            {
                normal = -normal;
            }

            Vector3 u = (eave - normal * Vector3.Dot(eave, normal)).normalized;
            Vector3 v = Vector3.Cross(normal, u).normalized;
            if (v.y < 0f)
            {
                v = -v;
            }

            Frame frame = new Frame(points[0], u, v, normal);
            List<Vector2> outline = new List<Vector2>();
            foreach (Vector3 p in points)
            {
                Vector3 d = p - points[0];
                outline.Add(new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, v)));
            }

            return new Panel { Outline = outline, Frame = frame, W0 = -thickness, W1 = 0f, AlongV = true };
        }

        /// <summary>The vertical closing under a slope along a cell edge (a, b in x/z with heights).</summary>
        private static Panel Gable(Vector2 a, Vector2 b, float yBase, float ha, float hb, float thickness)
        {
            if (Mathf.Max(Mathf.Abs(ha - yBase), Mathf.Abs(hb - yBase)) < 0.01f)
            {
                return null;
            }

            Panel panel = Upright(a, b, 0f, 1f, -thickness, 0f);
            float length = (b - a).magnitude;
            List<Vector2> outline = new List<Vector2> { new Vector2(0f, yBase), new Vector2(length, yBase) };
            if (Mathf.Abs(hb - yBase) > 0.01f)
            {
                outline.Add(new Vector2(length, hb));
            }

            if (Mathf.Abs(ha - yBase) > 0.01f)
            {
                outline.Add(new Vector2(0f, ha));
            }

            panel.Outline = outline;
            return panel;
        }

        public static List<Panel> Wall(float height, Rect2? hole, Style style)
        {
            float t = WallThickness(style);
            float extend = t * 0.5f - 0.004f;
            Panel wall = new Panel
            {
                Outline = RectPolygon(-1.5f - extend, 0f, 1.5f + extend, height),
                Frame = new Frame(Vector3.zero, Vector3.right, Vector3.up, Vector3.forward),
                W0 = -t * 0.5f,
                W1 = t * 0.5f,
                AlongV = true
            };
            if (hole.HasValue)
            {
                wall.Holes.Add(hole.Value);
            }

            return new List<Panel> { wall };
        }

        public static List<Panel> Foundation(bool triangle, Style style)
        {
            float t = WallThickness(style);
            List<Panel> panels = new List<Panel> { Horizontal(Cell(triangle), 0f, TopSlab) };
            List<Vector2> cell = Cell(triangle);
            for (int i = 0; i < cell.Count; i++)
            {
                panels.Add(Upright(cell[i], cell[(i + 1) % cell.Count], -FoundationDepth, -TopSlab + 0.02f, -t, 0f));
            }

            return panels;
        }

        public static List<Panel> Floor(bool triangle, Rect2? hole, Style style)
        {
            Panel floor = Horizontal(Cell(triangle), 0f, FloorThickness(style));
            if (hole.HasValue)
            {
                floor.Holes.Add(hole.Value);
            }

            return new List<Panel> { floor };
        }

        public static List<Panel> RoofFlat(Style style)
        {
            List<Panel> panels = new List<Panel> { Horizontal(Cell(false), 0f, FloorThickness(style) + 0.04f) };
            List<Vector2> cell = Cell(false);
            for (int i = 0; i < cell.Count; i++)
            {
                panels.Add(Upright(cell[i], cell[(i + 1) % cell.Count], 0f, 0.35f, -0.14f, 0f));
            }

            return panels;
        }

        /// <summary>Lean-to: rises 1.5 m from edge 0 (z = -1.5) to the opposite edge.</summary>
        public static List<Panel> RoofSloped(Style style)
        {
            float t = FloorThickness(style);
            List<Panel> panels = new List<Panel>
            {
                Facet(new[] { new Vector3(-1.5f, 0f, -1.5f), new Vector3(1.5f, 0f, -1.5f), new Vector3(1.5f, 1.5f, 1.5f), new Vector3(-1.5f, 1.5f, 1.5f) }, Vector3.right, t)
            };
            AddIfNotNull(panels, Gable(new Vector2(1.5f, -1.5f), new Vector2(1.5f, 1.5f), 0f, 0f, 1.5f, t));
            AddIfNotNull(panels, Gable(new Vector2(-1.5f, 1.5f), new Vector2(-1.5f, -1.5f), 0f, 1.5f, 0f, t));
            panels.Add(Upright(new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f), 0f, 1.5f - t, -t, 0f));
            return panels;
        }

        /// <summary>Triangle rising from edge 0 to the opposite corner.</summary>
        public static List<Panel> RoofTriangle(Style style)
        {
            float t = FloorThickness(style);
            Vector2 a = TriangleCell[0];
            Vector2 b = TriangleCell[1];
            Vector2 c = TriangleCell[2];
            List<Panel> panels = new List<Panel>
            {
                Facet(new[] { new Vector3(a.x, 0f, a.y), new Vector3(b.x, 0f, b.y), new Vector3(c.x, 1.5f, c.y) }, new Vector3(b.x - a.x, 0f, b.y - a.y), t)
            };
            AddIfNotNull(panels, Gable(b, c, 0f, 0f, 1.5f, t));
            AddIfNotNull(panels, Gable(c, a, 0f, 1.5f, 0f, t));
            return panels;
        }

        /// <summary>Corner piece: rises away from edges 0 and 3 to the far corner, two facets meeting on the diagonal.</summary>
        public static List<Panel> RoofCorner(Style style)
        {
            float t = FloorThickness(style);
            List<Panel> panels = new List<Panel>
            {
                Facet(new[] { new Vector3(-1.5f, 0f, -1.5f), new Vector3(1.5f, 0f, -1.5f), new Vector3(1.5f, 1.5f, 1.5f) }, Vector3.right, t),
                Facet(new[] { new Vector3(-1.5f, 0f, -1.5f), new Vector3(1.5f, 1.5f, 1.5f), new Vector3(-1.5f, 0f, 1.5f) }, Vector3.forward, t)
            };
            AddIfNotNull(panels, Gable(new Vector2(1.5f, -1.5f), new Vector2(1.5f, 1.5f), 0f, 0f, 1.5f, t));
            AddIfNotNull(panels, Gable(new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f), 0f, 1.5f, 0f, t));
            return panels;
        }

        /// <summary>Wedge descending 1.5 m from edge 0 (attached to the parent) to the far edge.</summary>
        public static List<Panel> Ramp(Style style)
        {
            float t = FloorThickness(style);
            List<Panel> panels = new List<Panel>
            {
                Facet(new[] { new Vector3(-1.5f, 0f, -1.5f), new Vector3(1.5f, 0f, -1.5f), new Vector3(1.5f, -1.5f, 1.5f), new Vector3(-1.5f, -1.5f, 1.5f) }, Vector3.right, t)
            };
            AddIfNotNull(panels, Gable(new Vector2(1.5f, -1.5f), new Vector2(1.5f, 1.5f), -1.5f, 0f - t, -1.5f, t));
            AddIfNotNull(panels, Gable(new Vector2(-1.5f, 1.5f), new Vector2(-1.5f, -1.5f), -1.5f, -1.5f, 0f - t, t));
            panels.Add(Upright(new Vector2(-1.5f, -1.5f), new Vector2(1.5f, -1.5f), -1.5f, -t, -t, 0f));
            return panels;
        }

        public const int StepsPerFlight = 6;
        public const float StepRise = 0.25f;

        /// <summary>U-shaped stairs inside a square cell: up along +z on the right, landing, back along -z on the left.</summary>
        public static List<Panel> Stairs(Style style)
        {
            List<Panel> panels = new List<Panel>();
            float run = 2f / StepsPerFlight;
            float tread = Mathf.Clamp(FloorThickness(style) * 0.6f, 0.06f, 0.14f);
            for (int k = 0; k < StepsPerFlight; k++)
            {
                float y = StepRise * (k + 1);
                float z0 = -1.5f + k * run;
                panels.Add(Horizontal(RectPolygon(0.05f, z0, 1.45f, z0 + run + 0.02f), y, tread));
                float y2 = 1.5f + StepRise * (k + 1);
                float z1 = 0.5f - k * run;
                if (k < StepsPerFlight - 1)
                {
                    panels.Add(Horizontal(RectPolygon(-1.45f, z1 - run - 0.02f, -0.05f, z1), y2, tread));
                }
                else
                {
                    panels.Add(Horizontal(RectPolygon(-1.45f, -1.5f, -0.05f, z1), y2, tread));
                }
            }

            panels.Add(Horizontal(RectPolygon(-1.45f, 0.5f, 1.45f, 1.5f), 1.5f, tread + 0.04f));

            // Stringers along the outer sides of both flights.
            Panel right = Upright(new Vector2(1.5f, -1.5f), new Vector2(1.5f, 1.5f), 0f, 1f, -0.07f, 0f);
            right.Outline = new List<Vector2> { new Vector2(0f, -0.05f), new Vector2(2f, 1.5f - 0.3f), new Vector2(2f, 1.5f + 0.05f), new Vector2(0f, 0.3f) };
            right.AlongV = false;
            panels.Add(right);
            Panel left = Upright(new Vector2(-1.5f, 1.5f), new Vector2(-1.5f, -1.5f), 0f, 1f, -0.07f, 0f);
            left.Outline = new List<Vector2> { new Vector2(1f, 1.5f - 0.3f), new Vector2(3f, 3f - 0.3f), new Vector2(3f, 3.05f), new Vector2(1f, 1.55f) };
            left.AlongV = false;
            panels.Add(left);

            // Posts under the landing.
            float postTop = 1.5f - tread - 0.04f;
            foreach (Vector2 p in new[] { new Vector2(1.38f, 1.38f), new Vector2(-1.38f, 1.38f), new Vector2(-1.38f, 0.58f), new Vector2(1.38f, 0.58f) })
            {
                panels.Add(PostPanel(new Vector3(p.x, 0f, p.y), postTop, 0.14f));
            }

            return panels;
        }

        public static List<Panel> Pillar(Style style)
        {
            return new List<Panel> { PostPanel(Vector3.zero, 3f, style == Style.Armored ? 0.36f : style == Style.Stone ? 0.34f : 0.28f) };
        }

        /// <summary>Three steps down from a foundation edge (local +z = outward, x along the edge).</summary>
        public static List<Panel> FoundationSteps(Style style)
        {
            float t = WallThickness(style);
            List<Panel> panels = new List<Panel>();
            for (int k = 0; k < 3; k++)
            {
                float top = -0.3f * (k + 1);
                panels.Add(Horizontal(RectPolygon(-1.5f, 0.4f * k, 1.5f, 0.4f * (k + 1) + 0.01f), top, 0.1f));
                if (k > 0)
                {
                    panels.Add(Upright(new Vector2(1.5f, 0.4f * k), new Vector2(-1.5f, 0.4f * k), top + 0.01f, -0.3f * k - 0.1f, -0.1f, 0f));
                }

                // Side skirts, one block per step (the stepped outline is not convex).
                panels.Add(Upright(new Vector2(1.5f, 0.4f * k), new Vector2(1.5f, 0.4f * (k + 1)), -FoundationDepth, top - 0.1f, -t, 0f));
                panels.Add(Upright(new Vector2(-1.5f, 0.4f * (k + 1)), new Vector2(-1.5f, 0.4f * k), -FoundationDepth, top - 0.1f, -t, 0f));
            }

            panels.Add(Upright(new Vector2(1.5f, 1.2f), new Vector2(-1.5f, 1.2f), -FoundationDepth, -0.9f - 0.1f, -t, 0f));
            return panels;
        }

        private static void AddIfNotNull(List<Panel> panels, Panel panel)
        {
            if (panel != null)
            {
                panels.Add(panel);
            }
        }

        // ------------------------------------------------------------------ collision

        public static void Solid(MeshData mesh, Panel panel)
        {
            UvMap map = new UvMap(panel.Frame.U, 1f, Vector2.zero);
            foreach (List<Vector2> piece in Subtract(panel.Outline, panel.Holes))
            {
                Prism(mesh, 0, piece, panel.Frame, panel.W0, panel.W1, map);
            }
        }

        /// <summary>A walkable slab from a to b (piece space), width along x from x0 to x1.</summary>
        public static void RampSolid(MeshData mesh, float x0, float x1, Vector2 zyStart, Vector2 zyEnd, float thickness)
        {
            Frame frame = new Frame(new Vector3(0f, 0f, 0f), Vector3.forward, Vector3.up, Vector3.right);
            List<Vector2> outline = new List<Vector2> { zyStart, zyEnd, zyEnd - new Vector2(0f, thickness), zyStart - new Vector2(0f, thickness) };
            Prism(mesh, 0, outline, frame, x0, x1, new UvMap(Vector3.forward, 1f, Vector2.zero));
        }

        // ------------------------------------------------------------------ tier styles

        public static void Render(MeshData mesh, Panel panel, Style style, System.Random random)
        {
            if (panel.Post)
            {
                RenderPost(mesh, panel, style, random);
                return;
            }

            switch (style)
            {
                case Style.Twig:
                    RenderTwig(mesh, panel, random);
                    break;
                case Style.Wood:
                    RenderWood(mesh, panel, random, true);
                    break;
                case Style.Drawing:
                    RenderWood(mesh, panel, random, false);
                    break;
                case Style.Stone:
                    RenderStone(mesh, panel, random);
                    break;
                case Style.Metal:
                    RenderMetal(mesh, panel, random);
                    break;
                case Style.Armored:
                    RenderArmored(mesh, panel, random);
                    break;
            }
        }

        private static UvMap Map(Vector3 grain, Style style, System.Random random)
        {
            return new UvMap(grain, UvScale(style), new Vector2((float)random.NextDouble(), (float)random.NextDouble()));
        }

        private static void Bounds2(List<Vector2> polygon, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector2 p in polygon)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
        }

        private static void RenderPost(MeshData mesh, Panel panel, Style style, System.Random random)
        {
            Bounds2(panel.Outline, out Vector2 min, out Vector2 max);
            Frame f = panel.Frame;
            float size = max.x - min.x;
            switch (style)
            {
                case Style.Twig:
                {
                    // A bundle of three sticks.
                    for (int i = 0; i < 3; i++)
                    {
                        float angle = i * 2.1f + (float)random.NextDouble() * 0.3f;
                        Vector3 offset = (f.U * Mathf.Cos(angle) + f.N * Mathf.Sin(angle)) * size * 0.22f;
                        Rod(mesh, i == 0 ? 0 : 1, f.Point((min.x + max.x) * 0.5f, min.y, 0f) + offset, f.Point((min.x + max.x) * 0.5f, max.y, 0f) + offset * 0.8f, size * 0.24f, 7, Map(f.V, style, random), random);
                    }

                    break;
                }

                case Style.Metal:
                    Prism(mesh, 1, panel.Outline, f, panel.W0, panel.W1, Map(f.V, style, random), 0.012f);
                    break;
                default:
                    Prism(mesh, 0, panel.Outline, f, panel.W0, panel.W1, Map(f.V, style, random), style == Style.Drawing ? 0f : 0.02f);
                    break;
            }
        }

        // Lashed sticks: a rim, parallel sticks, a few cross pieces and a diagonal.
        private static void RenderTwig(MeshData mesh, Panel panel, System.Random random)
        {
            const float radius = 0.04f;
            Frame f = panel.Frame;
            float mid = (panel.W0 + panel.W1) * 0.5f;
            float depth = (panel.W1 - panel.W0) * 0.5f;
            List<Rect2> cut = Expand(panel.Holes, radius * 1.2f);
            UvMap map = Map(f.U, Style.Twig, random);

            // Rim.
            List<Vector2> rim = Inset(panel.Outline, radius * 1.1f);
            for (int i = 0; i < rim.Count; i++)
            {
                Vector2 a = rim[i];
                Vector2 b = rim[(i + 1) % rim.Count];
                Vector2 d = (b - a).normalized * radius;
                foreach (Vector2[] piece in CutSegment(a - d, b + d, cut))
                {
                    TwigRod(mesh, 0, f, piece[0], piece[1], mid, radius * 1.15f, map, random);
                }
            }

            // Rims around openings.
            foreach (Rect2 hole in panel.Holes)
            {
                Rect2 r = new Rect2(hole.U0 - radius, hole.V0 - radius, hole.U1 + radius, hole.V1 + radius);
                Vector2[] corners = { new Vector2(r.U0, r.V0), new Vector2(r.U1, r.V0), new Vector2(r.U1, r.V1), new Vector2(r.U0, r.V1) };
                for (int i = 0; i < 4; i++)
                {
                    if (ClipSegment(panel.Outline, corners[i], corners[(i + 1) % 4], out float t0, out float t1))
                    {
                        Vector2 d = corners[(i + 1) % 4] - corners[i];
                        TwigRod(mesh, 0, f, corners[i] + d * t0, corners[i] + d * t1, mid, radius * 1.1f, map, random);
                    }
                }
            }

            // Parallel sticks, alternating slightly in depth so they look woven.
            Bounds2(panel.Outline, out Vector2 min, out Vector2 max);
            bool alongV = panel.AlongV;
            float acrossMin = alongV ? min.x : min.y;
            float acrossMax = alongV ? max.x : max.y;
            int index = 0;
            for (float s = acrossMin + 0.3f; s < acrossMax - 0.15f; s += 0.3f + (float)random.NextDouble() * 0.08f, index++)
            {
                Vector2 a = alongV ? new Vector2(s, min.y - 1f) : new Vector2(min.x - 1f, s);
                Vector2 b = alongV ? new Vector2(s, max.y + 1f) : new Vector2(max.x + 1f, s);
                if (!ClipSegment(Inset(panel.Outline, radius), a, b, out float t0, out float t1))
                {
                    continue;
                }

                Vector2 d = b - a;
                float w = mid + ((index & 1) == 0 ? 1f : -1f) * depth * 0.25f;
                foreach (Vector2[] piece in CutSegment(a + d * t0, a + d * t1, cut))
                {
                    TwigRod(mesh, 0, f, piece[0], piece[1], w, radius * (0.8f + (float)random.NextDouble() * 0.25f), map, random);
                }
            }

            // Cross pieces on both faces, tying the sticks together.
            float alongMin = alongV ? min.y : min.x;
            float alongMax = alongV ? max.y : max.x;
            float alongLength = alongMax - alongMin;
            int crosses = Mathf.Max(1, Mathf.RoundToInt(alongLength / 1.1f));
            for (int c = 0; c < crosses; c++)
            {
                float s = alongMin + alongLength * (c + 0.5f) / crosses;
                Vector2 a = alongV ? new Vector2(min.x - 1f, s) : new Vector2(s, min.y - 1f);
                Vector2 b = alongV ? new Vector2(max.x + 1f, s) : new Vector2(s, max.y + 1f);
                if (!ClipSegment(panel.Outline, a, b, out float t0, out float t1))
                {
                    continue;
                }

                Vector2 d = b - a;
                foreach (Vector2[] piece in CutSegment(a + d * t0, a + d * t1, cut))
                {
                    TwigRod(mesh, 1, f, piece[0], piece[1], mid + depth * 0.75f, radius * 0.8f, map, random);
                    TwigRod(mesh, 1, f, piece[0], piece[1], mid - depth * 0.75f, radius * 0.8f, map, random);
                }
            }

            // One diagonal brace.
            if (max.x - min.x > 1f && max.y - min.y > 1f)
            {
                Vector2 a = min;
                Vector2 b = max;
                if (ClipSegment(Inset(panel.Outline, radius * 2f), a - (b - a), b + (b - a), out float t0, out float t1))
                {
                    Vector2 start = a - (b - a);
                    Vector2 d = (b + (b - a)) - start;
                    foreach (Vector2[] piece in CutSegment(start + d * t0, start + d * t1, cut))
                    {
                        TwigRod(mesh, 1, f, piece[0], piece[1], mid + depth * 0.9f, radius * 0.9f, map, random);
                    }
                }
            }
        }

        private static void TwigRod(MeshData mesh, int submesh, Frame f, Vector2 a, Vector2 b, float w, float radius, UvMap map, System.Random random)
        {
            if ((b - a).sqrMagnitude < 0.01f)
            {
                return;
            }

            float jitter = 0.015f;
            Vector3 pa = f.Point(a, w + ((float)random.NextDouble() - 0.5f) * jitter);
            Vector3 pb = f.Point(b, w + ((float)random.NextDouble() - 0.5f) * jitter);
            Rod(mesh, submesh, pa, pb, radius, 6, map, random);
        }

        private static List<Rect2> Expand(List<Rect2> holes, float amount)
        {
            List<Rect2> output = new List<Rect2>();
            foreach (Rect2 hole in holes)
            {
                output.Add(new Rect2(hole.U0 - amount, hole.V0 - amount, hole.U1 + amount, hole.V1 + amount));
            }

            return output;
        }

        // Planks with small gaps on battens (the battens sit on the inner face / underside).
        private static void RenderWood(MeshData mesh, Panel panel, System.Random random, bool detailed)
        {
            Frame f = panel.Frame;
            Bounds2(panel.Outline, out Vector2 min, out Vector2 max);
            bool alongV = panel.AlongV;
            float thickness = panel.W1 - panel.W0;
            float battenDepth = thickness * 0.38f;
            float plankW0 = panel.W0 + battenDepth;
            Vector3 grain = alongV ? f.V : f.U;
            Vector3 acrossDir = alongV ? f.U : f.V;
            float acrossMin = alongV ? min.x : min.y;
            float acrossMax = alongV ? max.x : max.y;
            float gap = detailed ? 0.007f : 0f;

            float s = acrossMin;
            while (s < acrossMax - 0.01f)
            {
                float width = detailed ? 0.24f + (float)random.NextDouble() * 0.09f : 0.3f;
                float end = Mathf.Min(acrossMax, s + width);
                if (acrossMax - end < 0.1f)
                {
                    end = acrossMax;
                }

                Rect2 strip = alongV ? new Rect2(s + gap, min.y - 1f, end - gap, max.y + 1f) : new Rect2(min.x - 1f, s + gap, max.x + 1f, end - gap);
                List<Vector2> plank = ClipBox(panel.Outline, strip);
                float lift = detailed ? ((float)random.NextDouble() - 0.5f) * 0.008f : 0f;
                UvMap map = Map(grain, Style.Wood, random);
                foreach (List<Vector2> piece in Subtract(plank, panel.Holes))
                {
                    Prism(mesh, 0, piece, f, plankW0, panel.W1 + lift, map, detailed ? 0.008f : 0f);
                }

                s = end;
            }

            // Battens across the planks.
            float alongMin = alongV ? min.y : min.x;
            float alongMax = alongV ? max.y : max.x;
            float length = alongMax - alongMin;
            List<float> positions = new List<float>();
            if (length > 1.2f)
            {
                positions.Add(alongMin + 0.25f);
                positions.Add(alongMax - 0.25f);
                if (length > 2.6f)
                {
                    positions.Add((alongMin + alongMax) * 0.5f);
                }
            }
            else if (length > 0.3f)
            {
                positions.Add((alongMin + alongMax) * 0.5f);
            }

            List<Vector2> inner = Inset(panel.Outline, 0.03f);
            foreach (float p in positions)
            {
                Rect2 strip = alongV ? new Rect2(min.x - 1f, p - 0.075f, max.x + 1f, p + 0.075f) : new Rect2(p - 0.075f, min.y - 1f, p + 0.075f, max.y + 1f);
                UvMap map = Map(acrossDir, Style.Wood, random);
                foreach (List<Vector2> piece in Subtract(ClipBox(inner, strip), panel.Holes))
                {
                    Prism(mesh, 1, piece, f, panel.W0, plankW0 + 0.002f, map, detailed ? 0.006f : 0f);
                }
            }

            // Frame around openings: posts on both sides and a lintel on top.
            foreach (Rect2 hole in panel.Holes)
            {
                UvMap postMap = Map(f.V, Style.Wood, random);
                foreach (Rect2 r in new[]
                {
                    new Rect2(hole.U0 - 0.12f, min.y, hole.U0, max.y),
                    new Rect2(hole.U1, min.y, hole.U1 + 0.12f, max.y),
                    new Rect2(hole.U0 - 0.12f, hole.V1, hole.U1 + 0.12f, hole.V1 + 0.12f)
                })
                {
                    foreach (List<Vector2> piece in Subtract(ClipBox(inner, r), panel.Holes))
                    {
                        Prism(mesh, 1, piece, f, panel.W0, plankW0 + 0.002f, postMap, detailed ? 0.006f : 0f);
                    }
                }
            }
        }

        // Masonry slab; openings get dressed jambs and a lintel in the secondary stone.
        private static void RenderStone(MeshData mesh, Panel panel, System.Random random)
        {
            Frame f = panel.Frame;
            UvMap map = Map(f.U, Style.Stone, random);
            foreach (List<Vector2> piece in Subtract(panel.Outline, panel.Holes))
            {
                Prism(mesh, 0, piece, f, panel.W0, panel.W1, map, 0.03f);
            }

            foreach (Rect2 hole in panel.Holes)
            {
                UvMap trim = Map(f.U, Style.Stone, random);
                foreach (Rect2 r in new[]
                {
                    new Rect2(hole.U0 - 0.16f, hole.V0, hole.U0, hole.V1),
                    new Rect2(hole.U1, hole.V0, hole.U1 + 0.16f, hole.V1),
                    new Rect2(hole.U0 - 0.22f, hole.V1, hole.U1 + 0.22f, hole.V1 + 0.24f)
                })
                {
                    List<Vector2> block = ClipBox(panel.Outline, r);
                    if (block.Count >= 3)
                    {
                        Prism(mesh, 1, block, f, panel.W0 - 0.02f, panel.W1 + 0.02f, trim, 0.02f);
                    }
                }
            }
        }

        // Rusty sheet in a steel frame, with pressed ribs on both faces.
        private static void RenderMetal(MeshData mesh, Panel panel, System.Random random)
        {
            Frame f = panel.Frame;
            float mid = (panel.W0 + panel.W1) * 0.5f;
            UvMap frameMap = Map(f.U, Style.Metal, random);
            const float frameWidth = 0.1f;
            float sign = Area(panel.Outline) >= 0f ? 1f : -1f;
            for (int i = 0; i < panel.Outline.Count; i++)
            {
                Vector2 a = panel.Outline[i];
                Vector2 b = panel.Outline[(i + 1) % panel.Outline.Count];
                Vector2 d = (b - a).normalized;
                Vector2 inward = new Vector2(-d.y, d.x) * sign;
                List<Vector2> strip = Clip(panel.Outline, inward, frameWidth + Vector2.Dot(a, inward));
                foreach (List<Vector2> piece in Subtract(strip, panel.Holes))
                {
                    Prism(mesh, 1, piece, f, panel.W0, panel.W1, frameMap, 0.01f);
                }
            }

            foreach (Rect2 hole in panel.Holes)
            {
                foreach (Rect2 r in new[]
                {
                    new Rect2(hole.U0 - 0.08f, hole.V0, hole.U0, hole.V1 + 0.08f),
                    new Rect2(hole.U1, hole.V0, hole.U1 + 0.08f, hole.V1 + 0.08f),
                    new Rect2(hole.U0, hole.V1, hole.U1, hole.V1 + 0.08f)
                })
                {
                    List<Vector2> block = ClipBox(panel.Outline, r);
                    if (block.Count >= 3)
                    {
                        Prism(mesh, 1, block, f, panel.W0, panel.W1, frameMap, 0.01f);
                    }
                }
            }

            List<Vector2> sheet = Inset(panel.Outline, frameWidth * 0.6f);
            if (InRadius(panel.Outline) <= frameWidth)
            {
                return;
            }

            UvMap sheetMap = Map(panel.AlongV ? f.V : f.U, Style.Metal, random);
            foreach (List<Vector2> piece in Subtract(sheet, panel.Holes))
            {
                Prism(mesh, 0, piece, f, mid - 0.012f, mid + 0.012f, sheetMap);
            }

            // Ribs run across the sheet direction.
            Bounds2(panel.Outline, out Vector2 min, out Vector2 max);
            bool horizontal = panel.AlongV;
            float from = horizontal ? min.y : min.x;
            float to = horizontal ? max.y : max.x;
            float half = (panel.W1 - panel.W0) * 0.5f;
            float ribDepth = Mathf.Min(0.02f, half - 0.015f);
            if (ribDepth <= 0.003f)
            {
                return;
            }

            for (float p = from + 0.35f; p < to - 0.2f; p += 0.35f)
            {
                Rect2 strip = horizontal ? new Rect2(min.x - 1f, p - 0.025f, max.x + 1f, p + 0.025f) : new Rect2(p - 0.025f, min.y - 1f, p + 0.025f, max.y + 1f);
                foreach (List<Vector2> piece in Subtract(ClipBox(sheet, strip), panel.Holes))
                {
                    Prism(mesh, 0, piece, f, mid + 0.012f, mid + 0.012f + ribDepth, sheetMap, 0.004f);
                    Prism(mesh, 0, piece, f, mid - 0.012f - ribDepth, mid - 0.012f, sheetMap, 0.004f);
                }
            }
        }

        // A core slab clad on both faces in staggered plates; bolts on the outer plates.
        private static void RenderArmored(MeshData mesh, Panel panel, System.Random random)
        {
            Frame f = panel.Frame;
            const float plate = 0.05f;
            UvMap coreMap = Map(f.U, Style.Armored, random);
            foreach (List<Vector2> piece in Subtract(panel.Outline, panel.Holes))
            {
                Prism(mesh, 1, piece, f, panel.W0 + plate, panel.W1 - plate, coreMap, 0.02f);
            }

            Bounds2(panel.Outline, out Vector2 min, out Vector2 max);
            const float cellU = 1.05f;
            const float cellV = 0.78f;
            int row = 0;
            for (float v = min.y; v < max.y - 0.02f; v += cellV, row++)
            {
                float offset = (row & 1) == 1 ? cellU * 0.5f : 0f;
                for (float u = min.x - offset; u < max.x - 0.02f; u += cellU)
                {
                    Rect2 cell = new Rect2(u + 0.018f, v + 0.018f, u + cellU - 0.018f, v + cellV - 0.018f);
                    List<Vector2> clipped = ClipBox(panel.Outline, cell);
                    if (clipped.Count < 3)
                    {
                        continue;
                    }

                    UvMap map = Map(f.U, Style.Armored, random);
                    foreach (List<Vector2> piece in Subtract(clipped, panel.Holes))
                    {
                        Prism(mesh, 0, piece, f, panel.W1 - plate, panel.W1, map, 0.012f);
                        Prism(mesh, 0, piece, f, panel.W0, panel.W0 + plate, map);
                        if (piece.Count == 4 && Mathf.Abs(Area(piece)) > 0.25f)
                        {
                            foreach (Vector2 corner in Inset(piece, 0.07f))
                            {
                                List<Vector2> bolt = RectPolygon(corner.x - 0.022f, corner.y - 0.022f, corner.x + 0.022f, corner.y + 0.022f);
                                Prism(mesh, 1, bolt, f, panel.W1, panel.W1 + 0.014f, map);
                            }
                        }
                    }
                }
            }
        }
    }
}
