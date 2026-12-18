using System.Collections.Generic;
using UnityEngine;
using static Sweep.EditorTools.BuildingGeometry;
using static Sweep.EditorTools.BuildingShapes;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Models of the deployables that stand on a foundation: plank storage boxes with steel corner irons and the
    /// territory core cabinet. Piece space: y up from the floor top (y = 0), the front faces +Z (towards whoever
    /// placed it). Submesh 0 planks, 1 dark wood (posts, skids), 2 steel.
    /// </summary>
    public static class DeployableShapes
    {
        private const float Plank = 0.028f;

        // A plank face on the outside of a box: outward normal n, planks along u (horizontal) or v (vertical).
        private static void Face(MeshData mesh, Vector3 origin, Vector3 u, Vector3 v, Vector3 n, float u0, float v0, float u1, float v1, bool alongV, bool detailed, System.Random random, float thickness = Plank)
        {
            Panel panel = new Panel
            {
                Outline = RectPolygon(u0, v0, u1, v1),
                Frame = new Frame(origin, u, v, n),
                W0 = -thickness,
                W1 = 0f,
                AlongV = alongV
            };
            Render(mesh, panel, detailed ? Style.Wood : Style.Drawing, random);
        }

        private static UvMap SteelMap(Vector3 grain) => new UvMap(grain, 0.8f, Vector2.zero);

        /// <summary>Plank chest; large adds steel bands and rope handles become steel grips.</summary>
        public static MeshData StorageBox(float width, float height, float depth, bool large, bool detailed)
        {
            MeshData mesh = new MeshData();
            System.Random random = new System.Random(large ? 31 : 17);
            float hw = width * 0.5f;
            float hd = depth * 0.5f;
            float skid = 0.05f;
            float lid = 0.045f;
            float body = height - lid;

            // Skids under the box.
            UvMap darkX = new UvMap(Vector3.right, 1.2f, Vector2.zero);
            foreach (float z in new[] { -hd + 0.08f, hd - 0.08f })
            {
                Box(mesh, 1, new Vector3(0f, skid * 0.5f, z), new Vector3(width - 0.04f, skid, 0.07f), darkX, detailed ? 0.008f : 0f);
            }

            // Sides: horizontal planks; corner posts fill the joints.
            Face(mesh, new Vector3(0f, 0f, hd), Vector3.right, Vector3.up, Vector3.forward, -hw, skid, hw, body, false, detailed, random);
            Face(mesh, new Vector3(0f, 0f, -hd), Vector3.left, Vector3.up, Vector3.back, -hw, skid, hw, body, false, detailed, random);
            Face(mesh, new Vector3(hw, 0f, 0f), Vector3.back, Vector3.up, Vector3.right, -hd + Plank, skid, hd - Plank, body, false, detailed, random);
            Face(mesh, new Vector3(-hw, 0f, 0f), Vector3.forward, Vector3.up, Vector3.left, -hd + Plank, skid, hd - Plank, body, false, detailed, random);
            Box(mesh, 1, new Vector3(0f, skid + Plank * 0.5f, 0f), new Vector3(width - 2f * Plank, Plank, depth - 2f * Plank), darkX);
            UvMap darkY = new UvMap(Vector3.up, 1.2f, Vector2.zero);
            foreach (Vector2 c in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                Box(mesh, 1, new Vector3(c.x * (hw - 0.035f), (skid + body) * 0.5f, c.y * (hd - 0.035f)), new Vector3(0.06f, body - skid, 0.06f), darkY, detailed ? 0.006f : 0f);
            }

            // Lid: planks across, a little overhang, a batten frame underneath.
            Face(mesh, new Vector3(0f, height, 0f), Vector3.right, Vector3.forward, Vector3.up, -hw - 0.015f, -hd - 0.015f, hw + 0.015f, hd + 0.015f, false, detailed, random, lid);

            // Steel corner irons on every vertical edge, and along the lid edge at the corners.
            float iron = large ? 0.09f : 0.07f;
            float t = 0.004f;
            foreach (Vector2 c in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                float x = c.x * hw;
                float z = c.y * hd;
                float y0 = skid + 0.01f;
                float y1 = body - 0.01f;
                Box(mesh, 2, new Vector3(x - c.x * iron * 0.5f, (y0 + y1) * 0.5f, z + c.y * t * 0.5f), new Vector3(iron, y1 - y0, t), SteelMap(Vector3.up));
                Box(mesh, 2, new Vector3(x + c.x * t * 0.5f, (y0 + y1) * 0.5f, z - c.y * iron * 0.5f), new Vector3(t, y1 - y0, iron), SteelMap(Vector3.up));
                if (detailed)
                {
                    for (float y = y0 + 0.07f; y < y1 - 0.03f; y += 0.16f)
                    {
                        Box(mesh, 2, new Vector3(x - c.x * iron * 0.5f, y, z + c.y * (t + 0.004f)), new Vector3(0.016f, 0.016f, 0.008f), SteelMap(Vector3.right));
                        Box(mesh, 2, new Vector3(x + c.x * (t + 0.004f), y, z - c.y * iron * 0.5f), new Vector3(0.008f, 0.016f, 0.016f), SteelMap(Vector3.forward));
                    }
                }

                // Lid corner caps.
                Box(mesh, 2, new Vector3(x - c.x * iron * 0.5f + c.x * 0.015f, height - lid * 0.5f, z + c.y * (0.015f + t * 0.5f)), new Vector3(iron, lid + 0.01f, t), SteelMap(Vector3.right));
                Box(mesh, 2, new Vector3(x + c.x * (0.015f + t * 0.5f), height - lid * 0.5f, z - c.y * iron * 0.5f + c.y * 0.015f), new Vector3(t, lid + 0.01f, iron), SteelMap(Vector3.forward));
            }

            if (large)
            {
                // Two steel bands over the lid and down the front and back.
                foreach (float x in new[] { -width * 0.25f, width * 0.25f })
                {
                    Box(mesh, 2, new Vector3(x, height + t * 0.5f, 0f), new Vector3(0.06f, t, depth + 0.04f), SteelMap(Vector3.forward));
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Box(mesh, 2, new Vector3(x, (skid + height) * 0.5f, side * (hd + 0.017f)), new Vector3(0.06f, height - skid, t), SteelMap(Vector3.up));
                    }
                }
            }

            // Hasp on the front, grips on both ends.
            Box(mesh, 2, new Vector3(0f, body - 0.06f, hd + 0.006f), new Vector3(0.08f, 0.1f, 0.008f), SteelMap(Vector3.right), detailed ? 0.002f : 0f);
            Box(mesh, 2, new Vector3(0f, body + 0.005f, hd + 0.022f), new Vector3(0.05f, 0.06f, 0.01f), SteelMap(Vector3.right));
            foreach (float side in new[] { 1f, -1f })
            {
                float x = side * (hw + 0.01f);
                float y = body * 0.62f;
                Rod(mesh, 2, new Vector3(x + side * 0.03f, y, -0.1f), new Vector3(x + side * 0.03f, y, 0.1f), 0.011f, detailed ? 8 : 4, SteelMap(Vector3.forward), random);
                Box(mesh, 2, new Vector3(x + side * 0.015f, y, -0.11f), new Vector3(0.03f, 0.03f, 0.02f), SteelMap(Vector3.right));
                Box(mesh, 2, new Vector3(x + side * 0.015f, y, 0.11f), new Vector3(0.03f, 0.03f, 0.02f), SteelMap(Vector3.right));
            }

            return mesh;
        }

        /// <summary>A plank cabinet in a steel frame with two banded doors: the territory core.</summary>
        public static MeshData TerritoryCore(bool detailed)
        {
            MeshData mesh = new MeshData();
            System.Random random = new System.Random(53);
            const float width = 0.9f;
            const float height = 1.35f;
            const float depth = 0.55f;
            const float plinth = 0.09f;
            const float top = 0.05f;
            float hw = width * 0.5f;
            float hd = depth * 0.5f;
            float bodyTop = height - top;

            // Plinth and top slab in dark wood.
            UvMap darkX = new UvMap(Vector3.right, 1.2f, Vector2.zero);
            Box(mesh, 1, new Vector3(0f, plinth * 0.5f, -0.01f), new Vector3(width - 0.06f, plinth, depth - 0.06f), darkX, detailed ? 0.01f : 0f);
            Box(mesh, 1, new Vector3(0f, bodyTop + top * 0.5f, 0f), new Vector3(width + 0.06f, top, depth + 0.05f), darkX, detailed ? 0.012f : 0f);

            // Sides and back: vertical planks.
            Face(mesh, new Vector3(0f, 0f, -hd), Vector3.left, Vector3.up, Vector3.back, -hw, plinth, hw, bodyTop, true, detailed, random);
            Face(mesh, new Vector3(hw, 0f, 0f), Vector3.back, Vector3.up, Vector3.right, -hd, plinth, hd - 0.04f, bodyTop, true, detailed, random);
            Face(mesh, new Vector3(-hw, 0f, 0f), Vector3.forward, Vector3.up, Vector3.left, -hd, plinth, hd - 0.04f, bodyTop, true, detailed, random);

            // Steel frame: four corner posts and front rails top and bottom.
            UvMap steelY = SteelMap(Vector3.up);
            foreach (Vector2 c in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                Box(mesh, 2, new Vector3(c.x * (hw - 0.02f), (plinth + bodyTop) * 0.5f, c.y * (hd - 0.02f)), new Vector3(0.05f, bodyTop - plinth + 0.02f, 0.05f), steelY, detailed ? 0.004f : 0f);
            }

            foreach (float y in new[] { plinth + 0.025f, bodyTop - 0.025f })
            {
                Box(mesh, 2, new Vector3(0f, y, hd - 0.02f), new Vector3(width - 0.05f, 0.05f, 0.05f), SteelMap(Vector3.right), detailed ? 0.004f : 0f);
            }

            // Two doors, set just inside the frame, with straps, rivets and pull handles.
            float doorBottom = plinth + 0.06f;
            float doorTop = bodyTop - 0.06f;
            float doorFace = hd - 0.012f;
            float gap = 0.006f;
            for (int side = 0; side < 2; side++)
            {
                float u0 = side == 0 ? -hw + 0.045f : gap;
                float u1 = side == 0 ? -gap : hw - 0.045f;
                Face(mesh, new Vector3(0f, 0f, doorFace), Vector3.right, Vector3.up, Vector3.forward, u0, doorBottom, u1, doorTop, true, detailed, random, 0.035f);
                foreach (float y in new[] { doorBottom + 0.16f, doorTop - 0.16f })
                {
                    Box(mesh, 2, new Vector3((u0 + u1) * 0.5f, y, doorFace + 0.004f), new Vector3(u1 - u0 - 0.02f, 0.06f, 0.008f), SteelMap(Vector3.right), detailed ? 0.002f : 0f);
                    if (detailed)
                    {
                        for (float x = u0 + 0.05f; x < u1 - 0.03f; x += 0.1f)
                        {
                            Box(mesh, 2, new Vector3(x, y, doorFace + 0.011f), new Vector3(0.014f, 0.014f, 0.008f), SteelMap(Vector3.right));
                        }
                    }
                }

                float hx = side == 0 ? -0.05f : 0.05f;
                float hy = (doorBottom + doorTop) * 0.5f + 0.05f;
                Rod(mesh, 2, new Vector3(hx, hy - 0.09f, doorFace + 0.035f), new Vector3(hx, hy + 0.09f, doorFace + 0.035f), 0.01f, detailed ? 8 : 4, steelY, random);
                Box(mesh, 2, new Vector3(hx, hy - 0.095f, doorFace + 0.018f), new Vector3(0.02f, 0.02f, 0.035f), SteelMap(Vector3.forward));
                Box(mesh, 2, new Vector3(hx, hy + 0.095f, doorFace + 0.018f), new Vector3(0.02f, 0.02f, 0.035f), SteelMap(Vector3.forward));
            }

            // Claim plate: an octagonal steel badge on the top rail, and a small antenna mast at the back corner.
            List<Vector2> octagon = new List<Vector2>();
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.25f;
                octagon.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.07f);
            }

            Frame badge = new Frame(new Vector3(0f, bodyTop - 0.025f, hd + 0.005f), Vector3.right, Vector3.up, Vector3.forward);
            Prism(mesh, 2, octagon, badge, 0f, 0.012f, SteelMap(Vector3.right), detailed ? 0.003f : 0f);
            Rod(mesh, 2, new Vector3(hw - 0.08f, height, -hd + 0.08f), new Vector3(hw - 0.08f, height + 0.42f, -hd + 0.08f), 0.008f, detailed ? 6 : 4, steelY, random);
            Box(mesh, 2, new Vector3(hw - 0.08f, height + 0.015f, -hd + 0.08f), new Vector3(0.05f, 0.03f, 0.05f), steelY);
            return mesh;
        }
            // ------------------------------------------------------------------ phase 7 deployables

        private static List<Vector2> Circle(float radius, int sides, float phase = 0f)
        {
            List<Vector2> points = new List<Vector2>();
            for (int i = 0; i < sides; i++)
            {
                float a = phase + i * Mathf.PI * 2f / sides;
                points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }

            return points;
        }

        /// <summary>A straight, true cylinder (Rod wobbles like a stick, which is wrong for pipes and handles).</summary>
        private static void Pipe(MeshData mesh, int submesh, Vector3 a, Vector3 b, float radius, int sides, float chamfer = 0f)
        {
            Vector3 axis = b - a;
            float length = axis.magnitude;
            if (length < 1e-3f)
            {
                return;
            }

            axis /= length;
            Vector3 u = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) < 0.95f ? Vector3.Cross(axis, Vector3.up).normalized : Vector3.Cross(axis, Vector3.right).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            Prism(mesh, submesh, Circle(radius, sides), new Frame(a, u, v, axis), 0f, length, new UvMap(axis, 0.8f, Vector2.zero), chamfer);
        }

        private static List<Vector2> RoundedRect(float hw, float hd, float radius, int corner)
        {
            List<Vector2> points = new List<Vector2>();
            Vector2[] centers = { new Vector2(hw - radius, hd - radius), new Vector2(-hw + radius, hd - radius), new Vector2(-hw + radius, -hd + radius), new Vector2(hw - radius, -hd + radius) };
            for (int c = 0; c < 4; c++)
            {
                for (int i = 0; i <= corner; i++)
                {
                    float a = (c + i / (float)corner) * Mathf.PI * 0.5f;
                    points.Add(centers[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                }
            }

            return points;
        }

        /// <summary>
        /// Heavy carpenter's bench: thick plank top on dark posts with a lower shelf, a back board with hanging tools,
        /// a steel vise on the right end and steel corner brackets. 1.7 x 0.8 m, top at 0.9 m.
        /// </summary>
        public static MeshData Workbench(bool detailed)
        {
            MeshData mesh = new MeshData();
            System.Random random = new System.Random(71);
            const float width = 1.7f;
            const float depth = 0.8f;
            const float top = 0.9f;
            const float slab = 0.07f;
            float hw = width * 0.5f;
            float hd = depth * 0.5f;
            UvMap darkY = new UvMap(Vector3.up, 1.2f, Vector2.zero);
            UvMap darkX = new UvMap(Vector3.right, 1.2f, Vector2.zero);
            float chamfer = detailed ? 0.008f : 0f;

            // Legs, stretchers and the shelf.
            foreach (Vector2 c in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                Box(mesh, 1, new Vector3(c.x * (hw - 0.1f), (top - slab) * 0.5f, c.y * (hd - 0.08f)), new Vector3(0.09f, top - slab, 0.09f), darkY, chamfer);
            }

            foreach (float z in new[] { -hd + 0.08f, hd - 0.08f })
            {
                Box(mesh, 1, new Vector3(0f, 0.2f, z), new Vector3(width - 0.2f, 0.07f, 0.05f), darkX, chamfer);
                Box(mesh, 1, new Vector3(0f, top - slab - 0.05f, z), new Vector3(width - 0.2f, 0.09f, 0.05f), darkX, chamfer);
            }

            foreach (float x in new[] { -hw + 0.1f, hw - 0.1f })
            {
                Box(mesh, 1, new Vector3(x, 0.2f, 0f), new Vector3(0.05f, 0.07f, depth - 0.16f), new UvMap(Vector3.forward, 1.2f, Vector2.zero), chamfer);
            }

            Face(mesh, new Vector3(0f, 0.255f, 0f), Vector3.right, Vector3.forward, Vector3.up, -hw + 0.14f, -hd + 0.1f, hw - 0.14f, hd - 0.1f, false, detailed, random, 0.025f);

            // The top: thick planks running lengthwise, a little overhang.
            Face(mesh, new Vector3(0f, top, 0f), Vector3.right, Vector3.forward, Vector3.up, -hw, -hd, hw, hd, false, detailed, random, slab);

            // Back board with a tool rail; a saw blade and two hanging tools.
            float boardBottom = top + 0.02f;
            Box(mesh, 1, new Vector3(-hw + 0.1f, top + 0.45f, -hd + 0.04f), new Vector3(0.07f, 0.9f, 0.07f), darkY, chamfer);
            Box(mesh, 1, new Vector3(hw - 0.1f, top + 0.45f, -hd + 0.04f), new Vector3(0.07f, 0.9f, 0.07f), darkY, chamfer);
            Face(mesh, new Vector3(0f, 0f, -hd + 0.075f), Vector3.right, Vector3.up, Vector3.forward, -hw + 0.14f, boardBottom, hw - 0.14f, top + 0.82f, true, detailed, random, 0.022f);
            Pipe(mesh, 2, new Vector3(-hw + 0.2f, top + 0.7f, -hd + 0.11f), new Vector3(hw - 0.2f, top + 0.7f, -hd + 0.11f), 0.008f, detailed ? 8 : 4);
            // Saw: a thin steel blade with a wooden grip.
            List<Vector2> blade = new List<Vector2> { new Vector2(-0.3f, 0f), new Vector2(0.18f, 0f), new Vector2(0.18f, 0.13f), new Vector2(-0.3f, 0.07f) };
            Prism(mesh, 2, blade, new Frame(new Vector3(-0.35f, top + 0.42f, -hd + 0.09f), Vector3.right, Vector3.up, Vector3.forward), 0f, 0.003f, SteelMap(Vector3.right));
            Box(mesh, 1, new Vector3(-0.1f, top + 0.5f, -hd + 0.095f), new Vector3(0.12f, 0.1f, 0.03f), darkX, detailed ? 0.006f : 0f);
            // Hammer and wrench hanging from the rail.
            Box(mesh, 1, new Vector3(0.25f, top + 0.53f, -hd + 0.1f), new Vector3(0.03f, 0.3f, 0.025f), darkY, detailed ? 0.004f : 0f);
            Box(mesh, 2, new Vector3(0.25f, top + 0.4f, -hd + 0.1f), new Vector3(0.12f, 0.04f, 0.04f), SteelMap(Vector3.right), detailed ? 0.004f : 0f);
            Box(mesh, 2, new Vector3(0.45f, top + 0.52f, -hd + 0.1f), new Vector3(0.025f, 0.3f, 0.008f), SteelMap(Vector3.up), detailed ? 0.002f : 0f);
            Pipe(mesh, 2, new Vector3(0.45f, top + 0.36f, -hd + 0.095f), new Vector3(0.45f, top + 0.36f, -hd + 0.105f), 0.035f, detailed ? 10 : 6);

            // Steel vise on the right front corner.
            float vx = hw - 0.22f;
            float vz = hd + 0.05f;
            Box(mesh, 2, new Vector3(vx, top + 0.05f, hd - 0.06f), new Vector3(0.2f, 0.1f, 0.16f), SteelMap(Vector3.right), chamfer);
            Box(mesh, 2, new Vector3(vx, top + 0.08f, vz - 0.02f), new Vector3(0.2f, 0.12f, 0.04f), SteelMap(Vector3.right), chamfer);
            Box(mesh, 2, new Vector3(vx, top + 0.08f, vz + 0.06f), new Vector3(0.2f, 0.12f, 0.04f), SteelMap(Vector3.right), chamfer);
            Pipe(mesh, 2, new Vector3(vx, top + 0.06f, vz + 0.08f), new Vector3(vx, top + 0.06f, vz + 0.22f), 0.012f, detailed ? 8 : 4);
            Pipe(mesh, 2, new Vector3(vx - 0.1f, top + 0.06f, vz + 0.22f), new Vector3(vx + 0.1f, top + 0.06f, vz + 0.22f), 0.008f, detailed ? 8 : 4);

            // Corner brackets where the legs meet the top.
            float t = 0.004f;
            foreach (Vector2 c in new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f) })
            {
                Box(mesh, 2, new Vector3(c.x * (hw - 0.1f), top - slab - 0.08f, c.y * (hd - 0.08f + 0.045f + t * 0.5f)), new Vector3(0.12f, 0.12f, t), SteelMap(Vector3.right));
            }

            return mesh;
        }

        /// <summary>
        /// Stone smelting oven: courses of dressed stone around a firebox, a steel door with a grate, a steel top
        /// plate and a chimney pipe. Submesh 3 is the stone. About 1.1 x 1.0 m, 1.3 m high plus the pipe.
        /// </summary>
        public static MeshData Furnace(bool detailed)
        {
            MeshData mesh = new MeshData();
            System.Random random = new System.Random(83);
            const float width = 1.1f;
            const float depth = 1.0f;
            const float height = 1.25f;
            const float course = 0.17f;
            float hw = width * 0.5f;
            float hd = depth * 0.5f;
            UvMap stoneMap = new UvMap(Vector3.right, 1.1f, Vector2.zero);
            float chamfer = detailed ? 0.02f : 0f;

            // Inner core (hidden behind the blocks; keeps the silhouette closed between the courses). It stops short
            // of the front so the firebox and ore hatch have depth.
            const float cavity = 0.3f;
            Box(mesh, 3, new Vector3(0f, height * 0.5f, (-hd + 0.05f + hd - cavity) * 0.5f), new Vector3(width - 0.1f, height, depth - 0.05f - cavity), stoneMap);

            // Openings in the front: firebox (low) and the ore door (higher).
            Rect2 fireHole = new Rect2(-0.24f, 0.12f, 0.24f, 0.46f);
            Rect2 oreHole = new Rect2(-0.2f, 0.66f, 0.2f, 0.95f);
            int rows = Mathf.RoundToInt(height / course);
            for (int r = 0; r < rows; r++)
            {
                float y0 = r * course;
                float y1 = y0 + course - 0.008f;
                float offset = (r % 2) * 0.13f;
                // Four faces; blocks on each face run between the corners, staggered per course.
                for (int face = 0; face < 4; face++)
                {
                    Vector3 n = face == 0 ? Vector3.forward : face == 1 ? Vector3.right : face == 2 ? Vector3.back : Vector3.left;
                    Vector3 u = Vector3.Cross(Vector3.up, n);
                    float half = face % 2 == 0 ? hw : hd;
                    float reach = face % 2 == 0 ? hd : hw;
                    float u0 = -half + (face % 2 == 1 ? 0.06f : 0f);
                    float u1 = half - (face % 2 == 1 ? 0.06f : 0f);
                    float x = u0;
                    float first = 0.2f + offset;
                    while (x < u1 - 0.02f)
                    {
                        float length = x == u0 ? first : 0.24f + (float)random.NextDouble() * 0.12f;
                        float xe = Mathf.Min(u1, x + length);
                        float cu = (x + xe) * 0.5f;
                        bool skip = face == 0 && cu > fireHole.U0 - 0.02f && cu < fireHole.U1 + 0.02f && ((y0 + y1) * 0.5f > fireHole.V0 && (y0 + y1) * 0.5f < fireHole.V1
                                                                                                        || (y0 + y1) * 0.5f > oreHole.V0 && (y0 + y1) * 0.5f < oreHole.V1);
                        if (!skip)
                        {
                            float bulge = 0.06f + (float)random.NextDouble() * 0.015f;
                            Frame frame = new Frame(n * (reach - 0.05f) + Vector3.up * y0, u, Vector3.up, n);
                            Prism(mesh, 3, RectPolygon(x + 0.004f, 0f, xe - 0.004f, y1 - y0), frame, 0f, bulge, new UvMap(u, 1.1f, new Vector2((float)random.NextDouble(), (float)random.NextDouble())), chamfer);
                        }

                        x = xe;
                    }
                }
            }

            // Firebox and ore openings: steel frames, a dark recess, a grate and a hinged door on the ore hatch.
            float front = hd + 0.02f;
            UvMap soot = new UvMap(Vector3.right, 1f, Vector2.zero);
            foreach (Rect2 hole in new[] { fireHole, oreHole })
            {
                // A sooty tunnel from the front blocks back to the core.
                float zc = hd - cavity * 0.5f - 0.02f;
                float zl = cavity - 0.02f;
                float hu = (hole.U0 + hole.U1) * 0.5f;
                float hv = (hole.V0 + hole.V1) * 0.5f;
                Box(mesh, 1, new Vector3(hu, hv, hd - cavity - 0.01f), new Vector3(hole.U1 - hole.U0 + 0.06f, hole.V1 - hole.V0 + 0.06f, 0.02f), soot);
                Box(mesh, 1, new Vector3(hole.U0 - 0.02f, hv, zc), new Vector3(0.02f, hole.V1 - hole.V0 + 0.04f, zl), soot);
                Box(mesh, 1, new Vector3(hole.U1 + 0.02f, hv, zc), new Vector3(0.02f, hole.V1 - hole.V0 + 0.04f, zl), soot);
                Box(mesh, 1, new Vector3(hu, hole.V0 - 0.01f, zc), new Vector3(hole.U1 - hole.U0 + 0.06f, 0.02f, zl), soot);
                Box(mesh, 1, new Vector3(hu, hole.V1 + 0.01f, zc), new Vector3(hole.U1 - hole.U0 + 0.06f, 0.02f, zl), soot);
                Box(mesh, 2, new Vector3((hole.U0 + hole.U1) * 0.5f, hole.V1 + 0.02f, front), new Vector3(hole.U1 - hole.U0 + 0.1f, 0.04f, 0.05f), SteelMap(Vector3.right), detailed ? 0.004f : 0f);
                Box(mesh, 2, new Vector3((hole.U0 + hole.U1) * 0.5f, hole.V0 - 0.02f, front), new Vector3(hole.U1 - hole.U0 + 0.1f, 0.04f, 0.05f), SteelMap(Vector3.right), detailed ? 0.004f : 0f);
                Box(mesh, 2, new Vector3(hole.U0 - 0.03f, (hole.V0 + hole.V1) * 0.5f, front), new Vector3(0.04f, hole.V1 - hole.V0, 0.05f), SteelMap(Vector3.up), detailed ? 0.004f : 0f);
                Box(mesh, 2, new Vector3(hole.U1 + 0.03f, (hole.V0 + hole.V1) * 0.5f, front), new Vector3(0.04f, hole.V1 - hole.V0, 0.05f), SteelMap(Vector3.up), detailed ? 0.004f : 0f);
            }

            for (float x = fireHole.U0 + 0.06f; x < fireHole.U1 - 0.03f; x += 0.06f)
            {
                Pipe(mesh, 2, new Vector3(x, fireHole.V0, front - 0.005f), new Vector3(x, fireHole.V1, front - 0.005f), 0.009f, detailed ? 6 : 4);
            }

            // Ore door: a steel plate standing half open on its hinges, with a handle.
            Frame door = new Frame(new Vector3(oreHole.U0 - 0.02f, oreHole.V0, front + 0.03f), Quaternion.Euler(0f, -35f, 0f) * Vector3.right, Vector3.up, Quaternion.Euler(0f, -35f, 0f) * Vector3.forward);
            Prism(mesh, 2, RectPolygon(0f, 0f, oreHole.U1 - oreHole.U0 + 0.04f, oreHole.V1 - oreHole.V0), door, 0f, 0.012f, SteelMap(Vector3.right), detailed ? 0.003f : 0f);
            Vector3 handle = door.Point(oreHole.U1 - oreHole.U0 - 0.03f, (oreHole.V1 - oreHole.V0) * 0.5f, 0.012f);
            Pipe(mesh, 2, handle + Vector3.up * -0.05f + door.N * 0.03f, handle + Vector3.up * 0.05f + door.N * 0.03f, 0.008f, detailed ? 8 : 4);

            // Steel top plate with angle irons, and the chimney.
            Box(mesh, 2, new Vector3(0f, height + 0.012f, 0f), new Vector3(width + 0.04f, 0.024f, depth + 0.04f), SteelMap(Vector3.right), detailed ? 0.006f : 0f);
            foreach (Vector2 c in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                Box(mesh, 2, new Vector3(c.x * (hw + 0.012f), height * 0.5f, c.y * (hd + 0.012f)), new Vector3(0.05f, height, 0.05f), SteelMap(Vector3.up), detailed ? 0.004f : 0f);
            }

            Vector3 chimney = new Vector3(0.2f, height + 0.024f, -0.18f);
            Pipe(mesh, 2, chimney, chimney + Vector3.up * 1.05f, 0.1f, detailed ? 16 : 8);
            Pipe(mesh, 2, chimney, chimney + Vector3.up * 0.06f, 0.13f, detailed ? 16 : 8, detailed ? 0.01f : 0f);
            Pipe(mesh, 2, chimney + Vector3.up * 0.55f, chimney + Vector3.up * 0.6f, 0.115f, detailed ? 16 : 8);
            List<Vector2> cap = Circle(0.17f, detailed ? 16 : 8);
            Prism(mesh, 2, cap, new Frame(chimney + Vector3.up * 1.12f, Vector3.right, Vector3.forward, Vector3.up), 0f, 0.02f, SteelMap(Vector3.right));
            Pipe(mesh, 2, chimney + Vector3.up * 1.05f + new Vector3(0.09f, 0f, 0f), chimney + Vector3.up * 1.12f + new Vector3(0.09f, 0f, 0f), 0.008f, 4);
            Pipe(mesh, 2, chimney + Vector3.up * 1.05f + new Vector3(-0.09f, 0f, 0f), chimney + Vector3.up * 1.12f + new Vector3(-0.09f, 0f, 0f), 0.008f, 4);
            return mesh;
        }

        /// <summary>The glowing coals and flames inside the firebox (shown while the oven burns): one submesh.</summary>
        public static MeshData FurnaceFire()
        {
            MeshData mesh = new MeshData();
            System.Random random = new System.Random(5);
            const float hd = 0.5f;   // Furnace depth / 2
            UvMap map = new UvMap(Vector3.right, 0.5f, Vector2.zero);
            for (int i = 0; i < 9; i++)
            {
                float x = -0.18f + (float)random.NextDouble() * 0.36f;
                float z = hd - 0.3f + (float)random.NextDouble() * 0.15f;
                Box(mesh, 0, new Vector3(x, 0.15f + (float)random.NextDouble() * 0.03f, z), new Vector3(0.06f + (float)random.NextDouble() * 0.05f, 0.04f, 0.05f), map, 0.012f);
            }

            // Flame tongues: thin upright blades.
            for (int i = 0; i < 5; i++)
            {
                float x = -0.15f + i * 0.075f;
                float h = 0.14f + (float)random.NextDouble() * 0.12f;
                List<Vector2> flame = new List<Vector2> { new Vector2(-0.035f, 0f), new Vector2(0.035f, 0f), new Vector2(0.008f, h), new Vector2(-0.008f, h) };
                Prism(mesh, 0, flame, new Frame(new Vector3(x, 0.16f, hd - 0.22f), Vector3.right, Vector3.up, Vector3.forward), -0.01f, 0.01f, map);
            }

            return mesh;
        }

        /// <summary>
        /// Lantern post: a dark wooden post on a cross foot with a short arm, and a steel lantern with four glass
        /// panes (submesh 3) hanging from it. 1.75 m high; the light sits at about 1.3 m.
        /// </summary>
        public static MeshData LanternPost(bool detailed)
        {
            MeshData mesh = new MeshData();
            float chamfer = detailed ? 0.008f : 0f;
            UvMap darkY = new UvMap(Vector3.up, 1.2f, Vector2.zero);
            UvMap darkX = new UvMap(Vector3.right, 1.2f, Vector2.zero);

            Box(mesh, 1, new Vector3(0f, 0.04f, 0f), new Vector3(0.6f, 0.08f, 0.08f), darkX, chamfer);
            Box(mesh, 1, new Vector3(0f, 0.04f, 0f), new Vector3(0.08f, 0.08f, 0.6f), new UvMap(Vector3.forward, 1.2f, Vector2.zero), chamfer);
            Box(mesh, 1, new Vector3(0f, 0.88f, 0f), new Vector3(0.08f, 1.6f, 0.08f), darkY, chamfer);
            Box(mesh, 1, new Vector3(0f, 1.66f, 0.18f), new Vector3(0.06f, 0.06f, 0.44f), new UvMap(Vector3.forward, 1.2f, Vector2.zero), chamfer);
            // Diagonal brace under the arm.
            List<Vector2> brace = new List<Vector2> { new Vector2(0f, 0f), new Vector2(0.035f, 0f), new Vector2(0.26f, 0.22f), new Vector2(0.22f, 0.22f) };
            Prism(mesh, 1, brace, new Frame(new Vector3(0f, 1.41f, 0.04f), Vector3.forward, Vector3.up, Vector3.left), -0.02f, 0.02f, darkY);
            // Hook and chain.
            Vector3 hook = new Vector3(0f, 1.63f, 0.34f);
            Pipe(mesh, 2, hook, hook + Vector3.down * 0.08f, 0.006f, 6);

            // The lantern: base, four corner posts, glass, a pyramid roof and a ring.
            Vector3 l = new Vector3(0f, 1.18f, 0.34f);
            const float half = 0.085f;
            const float body = 0.26f;
            Box(mesh, 2, l + Vector3.up * 0.012f, new Vector3(half * 2f + 0.03f, 0.024f, half * 2f + 0.03f), SteelMap(Vector3.right), chamfer);
            foreach (Vector2 c in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                Box(mesh, 2, l + new Vector3(c.x * half, body * 0.5f + 0.024f, c.y * half), new Vector3(0.016f, body, 0.016f), SteelMap(Vector3.up));
            }

            Box(mesh, 3, l + Vector3.up * (body * 0.5f + 0.024f), new Vector3(half * 2f - 0.01f, body - 0.01f, half * 2f - 0.01f), new UvMap(Vector3.right, 0.4f, Vector2.zero));
            // Thin bars across the glass.
            foreach (float y in new[] { 0.1f, 0.18f })
            {
                Box(mesh, 2, l + Vector3.up * y, new Vector3(half * 2f + 0.006f, 0.008f, half * 2f + 0.006f), SteelMap(Vector3.right));
            }

            float roof = 0.024f + body;
            List<Vector2> square = RectPolygon(-half - 0.02f, -half - 0.02f, half + 0.02f, half + 0.02f);
            Prism(mesh, 2, square, new Frame(l + Vector3.up * roof, Vector3.right, Vector3.forward, Vector3.up), 0f, 0.018f, SteelMap(Vector3.right));
            List<Vector2> small = RectPolygon(-0.035f, -0.035f, 0.035f, 0.035f);
            Prism(mesh, 2, small, new Frame(l + Vector3.up * (roof + 0.018f), Vector3.right, Vector3.forward, Vector3.up), 0f, 0.05f, SteelMap(Vector3.right));
            Pipe(mesh, 2, l + Vector3.up * (roof + 0.068f), l + Vector3.up * (roof + 0.11f), 0.012f, 6);
            Pipe(mesh, 2, l + Vector3.up * (roof + 0.11f) + Vector3.left * 0.03f, l + Vector3.up * (roof + 0.11f) + Vector3.right * 0.03f, 0.006f, 6);
            return mesh;
        }

        /// <summary>Where the lantern's light goes, in piece space.</summary>
        public static readonly Vector3 LanternLight = new Vector3(0f, 1.32f, 0.34f);

        /// <summary>
        /// A quilted sleeping bag lying flat with a rolled-up hood at the head: six padded sections of fabric
        /// (submesh 3) and a steel zip along one side. 0.8 x 2.0 m.
        /// </summary>
        public static MeshData SleepingBag(bool detailed)
        {
            MeshData mesh = new MeshData();
            const float width = 0.78f;
            const float length = 1.9f;
            const int sections = 6;
            UvMap fabric = new UvMap(Vector3.right, 0.35f, Vector2.zero);
            float sectionLength = length / sections;
            for (int i = 0; i < sections; i++)
            {
                float z = -length * 0.5f + (i + 0.5f) * sectionLength;
                // The foot end narrows a little, like a mummy bag.
                float w = Mathf.Lerp(0.66f, width, Mathf.Clamp01(i / 2f));
                float h = 0.1f + (i == sections - 1 ? 0.01f : 0f);
                List<Vector2> outline = RoundedRect(w * 0.5f, sectionLength * 0.5f + 0.01f, detailed ? 0.05f : 0.03f, detailed ? 4 : 1);
                Prism(mesh, 3, outline, new Frame(new Vector3(0f, 0f, z), Vector3.right, Vector3.forward, Vector3.up), 0f, h, fabric, detailed ? 0.045f : 0f);
            }

            // Hood: a padded roll across the head end, and a small pillow on it.
            float head = length * 0.5f + 0.06f;
            Pipe(mesh, 3, new Vector3(-width * 0.5f + 0.02f, 0.09f, head), new Vector3(width * 0.5f - 0.02f, 0.09f, head), 0.09f, detailed ? 14 : 6, detailed ? 0.02f : 0f);
            List<Vector2> pillow = RoundedRect(0.24f, 0.12f, detailed ? 0.06f : 0.03f, detailed ? 4 : 1);
            Prism(mesh, 3, pillow, new Frame(new Vector3(0f, 0.1f, head - 0.2f), Vector3.right, Vector3.forward, Vector3.up), 0f, 0.07f, fabric, detailed ? 0.03f : 0f);

            // Zip along the right side and a pull tab.
            Box(mesh, 2, new Vector3(width * 0.5f - 0.03f, 0.105f, 0.15f), new Vector3(0.012f, 0.006f, length * 0.8f), SteelMap(Vector3.forward));
            Box(mesh, 2, new Vector3(width * 0.5f - 0.03f, 0.112f, length * 0.55f - 0.2f), new Vector3(0.02f, 0.006f, 0.05f), SteelMap(Vector3.forward));
            return mesh;
        }
    }
}
